using System.Collections.Generic;
using System.Linq;
using DV;
using DV.Simulation.Cars;
using DV.Simulation.Ports;
using LocoSim.Implementations;
using RealisticFiring.Sim;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The ashpan's hopper handle, on the outside of the loco, worked from
    /// the ground: a copy of the S282's brake cylinder release handle (a rod
    /// out from the side with a pull handle at its end), its brake behaviour
    /// removed and its button set to hold: held, the hopper doors open and
    /// the ashes fall out; let go, they shut. It sticks out on the fireman's
    /// side at the back of the firebox, with an ASHPAN plate on the side by
    /// it. It is added to the car's external interactables each time they
    /// load (the cab's interior is gone once the player steps down), once the
    /// grate's place in the car is known from a cab of the livery.
    /// </summary>
    internal sealed class AshpanLever : MonoBehaviour
    {
        private const string RootName = "[RealisticFiring ashpan lever]";

        // The brake cylinder release handle on the S282's tender: a rod
        // straight out along its z with the pull at its end (the engine's own
        // is a valve with its rod along the frame, so it pointed forward).
        private const string SourceHandleLivery = "LocoS282B";
        private const string SourceHandle = "BrakeCylinderRelease";
        private const string SourceButton = "C brake_cylinder_release";

        // The handle: this far under the grate and this far forward of its
        // back edge, its pull this far out from the side of the loco found by
        // a ray in from beyond it, in m, unless seated. The rod runs this far from its root to the pull.
        private const float BelowGrate = 0.3f;
        private const float AlongFromGrateBack = 0.2f;
        private const float PullOut = 0.3f;
        private const float RodLength = 0.86f;
        private const float SideSearch = 3f;
        private const float FallbackHalfWidth = 1.4f;

        // The plate on the side above the rod, in m.
        private const float PlateUp = 0.14f;

        // Liveries whose handle has no hanger live in LocomotiveProfiles (Cab.AshpanNoHanger).
        // The hanger is one mesh with the rod, not readable to cut, so the rod's
        // model is hidden and the rod drawn again bare, from the loco's side
        // out, as the model has it (read offline, 2026-10-17): the rod 8.5 mm
        // round to the collar, 20 mm round from 0.84 to 0.86 m along, and a
        // boss 13 mm round to 0.875 m; the hanger a strap rising 0.3 m from
        // it at 0.8 m along, with its own collider.
        private const float RodRadius = 0.0085f;
        private const float CollarRadius = 0.019f;
        private const float CollarFrom = 0.84f;
        private const float CollarTo = 0.86f;
        private const float BossRadius = 0.013f;
        private const float BossTo = 0.875f;
        private const float RodIntoSide = 0.03f;

        private static bool TryProfilePull(string livery, out Vector3 pull)
        {
            if (LocomotiveProfiles.TryGet(livery, out var profile) && profile.Cab.AshpanPull is Vector3 seated)
            {
                pull = seated;
                return true;
            }
            pull = default;
            return false;
        }

        // Seats set this session on the seating bench (SeatingBench, a
        // development tool), by livery: they come first and are never saved.
        // And where each livery's pull was last built, for the bench to start from.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, Vector3> DevPlacements = new Dictionary<string, Vector3>();
#endif
        private static readonly Dictionary<string, Vector3> BuiltPulls = new Dictionary<string, Vector3>();

        /// <summary>Where <paramref name="livery"/>'s pull is seated (the bench's or the profile's), or last built; false before one is built.</summary>
        internal static bool TrySeat(string livery, out Vector3 pull) =>
#if PUBLIC_RELEASE
            TryProfilePull(livery, out pull) || MakerFitRegistry.TryGetAshpan(livery, out pull) || BuiltPulls.TryGetValue(livery, out pull);
#else
            DevPlacements.TryGetValue(livery, out pull) || TryProfilePull(livery, out pull) || MakerFitRegistry.TryGetAshpan(livery, out pull) || BuiltPulls.TryGetValue(livery, out pull);
#endif

        private static readonly HashSet<AshpanLever> Levers = new HashSet<AshpanLever>();

        /// <summary>Rebuilds every loaded lever, as the seating bench moves it.</summary>
        public static void RebuildLoaded()
        {
            foreach (var lever in Levers.ToList())
            {
                if (lever == null || lever.car == null)
                {
                    Levers.Remove(lever);
                    continue;
                }
                var root = lever.car.loadedExternalInteractables;
                var old = root != null ? root.transform.Find(RootName) : null;
                if (old != null)
                    DestroyImmediate(old.gameObject);
                lever.OnLoaded(root);
            }
        }

        private TrainCar car;
        private RealisticFirebox firebox;
        private Port port;
        private float nextTry;

        public static void Attach(TrainCar car, RealisticFirebox firebox, Port port)
        {
            if (car == null || firebox == null || port == null || OilBurnerFit.IsOilBurner(car) || car.GetComponent<AshpanLever>() != null)
                return;
            var lever = car.gameObject.AddComponent<AshpanLever>();
            lever.car = car;
            lever.firebox = firebox;
            lever.port = port;
        }

        private void Start()
        {
            Levers.Add(this);
            car.ExternalInteractableLoaded += OnLoaded;
            car.ExternalInteractableAboutToBeUnloaded += OnUnloading;
            OnLoaded(car.loadedExternalInteractables);
        }

        private void OnDestroy()
        {
            Levers.Remove(this);
            if (car != null)
            {
                car.ExternalInteractableLoaded -= OnLoaded;
                car.ExternalInteractableAboutToBeUnloaded -= OnUnloading;
            }
        }

        // The grate's place comes from the cab; until a cab of the livery has
        // loaded there is nowhere to put the lever, so look again now and then.
        private void Update()
        {
            if (Time.time < nextTry)
                return;
            nextTry = Time.time + 2f;
            var root = car.loadedExternalInteractables;
            if (root != null && root.transform.Find(RootName) == null)
                OnLoaded(root);
        }

        private void OnLoaded(GameObject root)
        {
            if (root == null || root.transform.Find(RootName) != null
#if PUBLIC_RELEASE
                || (!firebox.GrateBox.HasValue && !TryProfilePull(car.carLivery.id, out _) && !MakerFitRegistry.TryGetAshpan(car.carLivery.id, out _)))
#else
                || (!firebox.GrateBox.HasValue && !TryProfilePull(car.carLivery.id, out _) && !DevPlacements.ContainsKey(car.carLivery.id) && !MakerFitRegistry.TryGetAshpan(car.carLivery.id, out _)))
#endif
                return;
            var result = Build(root.transform);
            if (result != null)
                Main.Mod.Logger.Log($"{car.ID}: {result}");
        }

        private static void OnUnloading(GameObject root)
        {
            var old = root != null ? root.transform.Find(RootName) : null;
            if (old != null)
                Destroy(old.gameObject);
        }

        private string Build(Transform root)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            if (!Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var livery) || livery.interiorPrefab == null)
                return $"no {StokerCab.SourceLivery} cab to take the ashpan plate from";
            if (!Globals.G.Types.TryGetLivery(SourceHandleLivery, out var tender) || tender.externalInteractablesPrefab == null)
                return $"no {SourceHandleLivery} to take the ashpan handle from";
            var source = tender.externalInteractablesPrefab.transform.Find(SourceHandle);
            var sourceButton = source != null ? source.Find(SourceButton) : null;
            if (sourceButton == null || sourceButton.localPosition.z < 0.5f * RodLength)
                return $"no brake cylinder release handle with its pull out at the end of its rod on the {SourceHandleLivery} to copy for the ashpan";
            var cabPrefab = livery.interiorPrefab.transform;
            var sourceValve = cabPrefab.Find(StokerCab.SourceValve);
            var sourceControl = sourceValve != null ? sourceValve.Find(StokerCab.SourceControl) : null;
            var sourceLabel = cabPrefab.Find(StokerCab.SourceLabel);

            // On the fireman's side (left, -x), at the back of the grate, under
            // it, unless seated for the livery.
            var frame = car.transform;
#if PUBLIC_RELEASE
            var seatedFor = TryProfilePull(car.carLivery.id, out var seated) || MakerFitRegistry.TryGetAshpan(car.carLivery.id, out seated);
#else
            var seatedFor = DevPlacements.TryGetValue(car.carLivery.id, out var seated) || TryProfilePull(car.carLivery.id, out seated)
                || MakerFitRegistry.TryGetAshpan(car.carLivery.id, out seated);
#endif
            // On these frames a side ray can find the wheels or the running board.
            var guided = CompactCabFittings.Fits(car.carLivery.id);
            float pull, y, z, side;
            bool found;
            if (seatedFor)
            {
                (pull, y, z) = (seated.x, seated.y, seated.z);
                side = CompactCabFittings.SideFrame(car.carLivery.id);
                found = guided || TryFindSide(-SideSearch, y, z, out side);
            }
            else
            {
                var grate = firebox.GrateBox.Value;
                y = grate.min.y - BelowGrate;
                // From the grate's back, by the door: its forward end on an
                // engine fired from the front (FiringFrame).
                z = FiringFrame.Reversed(car) ? grate.max.z - AlongFromGrateBack : grate.min.z + AlongFromGrateBack;
                found = TryFindSide(-SideSearch, y, z, out side);
                if (!found)
                    side = -FallbackHalfWidth;
                pull = side - PullOut;
            }
            // The nameplate sits on the guide's pad or the first wall in from the pull.
            BuiltPulls[car.carLivery.id] = new Vector3(pull, y, z);
            var wall = side - .041f;
            if (!guided && !TryFindSide(pull - 0.05f, y + PlateUp, z, out wall))
                wall = pull + PullOut;

            var holderRoot = new GameObject(RootName);
            holderRoot.SetActive(false);
            holderRoot.transform.SetParent(root, false);

            var ashFit = LocomotiveProfiles.For(car)?.Cab.Fittings?.Ashpan;
            if (ashFit is ModeledFitting am && am.Source == FittingModelSource.SantaFeBr95
#if !PUBLIC_RELEASE
                && (!am.HonorDevOverride || !DevPlacements.ContainsKey(car.carLivery.id))
#endif
                && SantaFeBr95Fittings.Get(am.Key) is S282CabFittingsModel.Fitting guide)
            {
                SantaFeBr95Fittings.Mount(car, holderRoot.transform, am.Key, guide, cabPrefab);
                found = true;
                side = wall = guide.Origin.x;
            }

            // The rod out from the side, its pull at the end, pointing away
            // from the loco: its own z runs from its root to the pull.
            var handle = Object.Instantiate(source.gameObject, holderRoot.transform, false).transform;
            CopiedMaterials.Own(handle.gameObject);
            handle.name = RealisticFirebox.AshpanControl.Id;
            handle.SetPositionAndRotation(frame.TransformPoint(new Vector3(pull + RodLength, y, z)),
                Quaternion.LookRotation(-frame.right, frame.up));

            var boringGuide = BoringCabFittings.TryGet(car.carLivery.id, "ash", out var rodGuide);
            if (boringGuide)
            {
                // Remove both tender LODs and their colliders, keeping the
                // full moving button and its own interaction area.
                handle.Find("StaticPart")?.gameObject.SetActive(false);
                BoringCabFittings.Mount(rodGuide, holderRoot.transform, frame.TransformPoint(new Vector3(pull, y, z)),
                    Quaternion.LookRotation(frame.right, frame.up));
            }
            else if (LocomotiveProfiles.For(car.carLivery.id)?.Cab.AshpanNoHanger == true || MakerFitRegistry.AshpanNoHanger(car.carLivery.id))
                DropHanger(handle, pull + RodLength - (found ? side : wall) - (guided ? .002f : RodIntoSide), guided);

            if (guided)
                CompactCabFittings.Ashpan(handle, pull + RodLength - side);

            var button = handle.Find(SourceButton);
            foreach (var brake in button.GetComponents<MonoBehaviour>().Where(c => c != null && c.GetType().Name == "BrakeCylinderReleaseButtonFeeder").ToList())
                Object.DestroyImmediate(brake);
            var spec = button.GetComponent<DV.CabControls.Spec.Button>();
            if (spec == null)
            {
                Destroy(holderRoot);
                return "the brake cylinder release handle has no button to copy for the ashpan";
            }
            // Held, it stays pressed; let go, it comes back.
            spec.isToggle = true;
            spec.isTogglingBack = true;
            // The tender's 220 mm desktop sphere would reach the 4F's step.
            // Keep the full stroke inside a narrow target over the T-pull.
            if (LocomotiveProfiles.For(car)?.Cab.CompactCab?.NarrowAshpanTarget == true && spec.nonVrStaticInteractionArea != null)
            {
                var sphere = spec.nonVrStaticInteractionArea.GetComponentInChildren<SphereCollider>(true);
                if (sphere != null)
                {
                    var target = sphere.gameObject.AddComponent<BoxCollider>();
                    target.isTrigger = true;
                    target.center = sphere.center - Vector3.forward * .020f;
                    target.size = new Vector3(.042f, .172f, .256f);
                    DestroyImmediate(sphere);
                }
            }
            var feeder = button.gameObject.AddComponent<InteractablePortFeeder>();
            feeder.portId = RealisticFirebox.AshpanControl.PortId;
            button.gameObject.AddComponent<SimControlBinder>().Bind(feeder, port);
            button.gameObject.AddComponent<HoverName>().Source = Hover;

            // The plate on the loco's side above the rod, facing out: a frame
            // whose z points into the side, as a valve's wheel faces back
            // along its z.
            if (!boringGuide && sourceControl != null && sourceLabel != null)
            {
                var plate = new GameObject("label frame").transform;
                plate.SetParent(handle, false);
                plate.SetPositionAndRotation(frame.TransformPoint(new Vector3(wall - 0.01f, y + (guided ? .048f : PlateUp), z)),
                    Quaternion.LookRotation(frame.right, frame.up));
                StokerCab.PlaceLabel(sourceControl, sourceLabel, plate, holderRoot.transform,
                    holderRoot.transform.InverseTransformPoint(plate.position), "ASHPAN");
            }
            holderRoot.SetActive(true);

            return $"ashpan handle out on the left side, its pull at ({pull:F2}, {y:F2}, {z:F2}) m in the car frame" +
                   (seatedFor ? " (seated for the livery)" : found ? $", the side at x {side:F2}" : " (no side of the loco found there; guessed)") +
                   (boringGuide || guided ? ", its plate on the rod guide" : $", its plate on the wall at x {wall:F2}");
        }

        // Hides the handle's rod and hanger and draws the rod alone from
        // from m along it (its root's end, inside the loco, unseen) to the pull.
        private static void DropHanger(Transform handle, float from, bool guided)
        {
            var staticPart = handle.Find("StaticPart");
            if (staticPart == null)
                return;
            var layer = handle.gameObject.layer;
            var model = staticPart.Find("model");
            if (model != null)
            {
                foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    layer = renderer.gameObject.layer;
                    renderer.enabled = false;
                }
            }
            var colliders = staticPart.Find("Colliders");
            if (colliders != null)
            {
                // A guided rod ends at the side frame. Discard the tender's full-length capsule too.
                foreach (var collider in colliders.GetComponentsInChildren<Collider>(true))
                    if (guided || collider is BoxCollider)
                        DestroyImmediate(collider);
            }
            from = Mathf.Clamp(from, 0f, CollarFrom - 0.05f);
            var rod = new Shed.FittingMesh();
            rod.Rod(Shed.Metal.Iron, RodRadius, from, CollarFrom + 0.002f, Vector3.zero, Vector3.forward);
            rod.Rod(Shed.Metal.Iron, CollarRadius, CollarFrom, CollarTo, Vector3.zero, Vector3.forward);
            rod.Rod(Shed.Metal.Iron, BossRadius, CollarTo - 0.001f, BossTo, Vector3.zero, Vector3.forward);
            if (guided)
                CompactCabFittings.Draw(rod, staticPart, "RealisticFiring ashpan rod", layer);
            else
                rod.Build(staticPart, "RealisticFiring ashpan rod", layer);
        }

        // The first surface of this car in toward its middle from a point on
        // its left, at x in the car frame.
        private bool TryFindSide(float fromX, float y, float z, out float side)
        {
            side = 0f;
            var frame = car.transform;
            var from = frame.TransformPoint(new Vector3(fromX, y, z));
            // Each collider in its own body's pose, the hits where drawn (CabRay).
            foreach (var hit in CabRay.CastAll(car, from, frame.right, -fromX))
            {
                side = frame.InverseTransformPoint(hit.Point).x;
                return true;
            }
            return false;
        }

        private string Hover()
        {
            var model = firebox.Model;
            var open = port.Value > 0.05f;
            return $"{RealisticFirebox.AshpanControl.Label}: {(open ? "open, ashes falling" : "hold to let the ashes out")}; " +
                   $"ashpan {Readout.Mass(model.Ashpan, "F0")} ({model.AshpanFill:P0}{(model.AshpanFill >= 0.5f ? ", clean it" : "")}); " +
                   (Shed.ShedStands.CanDisposeAsh(car) ? "service area: no disposal fee" : "outside service area: environmental fee");
        }
    }
}
