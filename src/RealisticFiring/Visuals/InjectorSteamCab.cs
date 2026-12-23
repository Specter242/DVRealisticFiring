using System.Collections.Generic;
using System.Linq;
using DV;
using DV.CabControls;
using DV.Simulation.Cars;
using DV.Simulation.Ports;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using TMPro;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Visuals
{
 internal static class InjectorSteamCab
    {
        internal const string RootName = "[RealisticFiring injector steam]";
        private const string SourceLivery = "LocoS282A";
        private const string SanderHolder = "Right/Sand";
        private const string SanderControl = "C_Sand";

        // On the backhead, from behind the stock control's handle: toward the
        // cab's middle and up, in m; looked for forward from this far behind
        // the handle, up to this far.
        private const float Across = 0.15f;
        private const float Up = 0.1f;
        private const float LookFrom = 0.3f;
        private const float BackheadSearch = 1.5f;

        // Its plate's middle this far under the lever's housing, and standing
        // this far proud of the surface, in m.
        private const float PlateGap = 0.035f;
        private const float PlateProud = 0.004f;

        // Per-locomotive steam lever seats, fixed seats, side seats, dummy
        // wheels, and water seats live in LocomotiveProfiles.
        private static readonly Vector3 SeatTurns = new Vector3(-180f, 0f, 2f);

        private static bool TryProfileSeat(string livery, out (Vector3 Move, Vector3 Turns) seat)
        {
            if (LocomotiveProfiles.TryGet(livery, out var profile) && profile.Cab.InjectorSteamSeat is (Vector3, Vector3) found)
            {
                seat = found;
                return true;
            }
            seat = default;
            return false;
        }

        // Seats set this session on the seating bench (SeatingBench, a
        // development tool), by livery: they come first and are never saved.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, (Vector3 Move, Vector3 Turns)> DevSeats = new Dictionary<string, (Vector3, Vector3)>();
#endif

        /// <summary>The backhead lever's seat for <paramref name="livery"/>: the bench's, the profile's, or none (no move, the usual turns).</summary>
        internal static (Vector3 Move, Vector3 Turns) SeatFor(string livery) =>
#if PUBLIC_RELEASE
            TryProfileSeat(livery, out var seat) ? seat
            : MakerFitRegistry.TryGetInjectorSteamSeat(livery, out var maker) ? maker
#else
            DevSeats.TryGetValue(livery, out var dev) ? dev
            : TryProfileSeat(livery, out var seat) ? seat
            : MakerFitRegistry.TryGetInjectorSteamSeat(livery, out var maker) ? maker
#endif
            : (Vector3.zero, SeatTurns);

        /// <summary>Rebuilds every loaded cab's steam levers, as the seating bench moves them.</summary>
        public static void RebuildLoaded()
        {
            foreach (var rig in InjectorRig.All.ToList())
                Rebuild(rig.Car);
        }

 public static void Rebuild(TrainCar car)
        {
            var interior = car != null && car.loadedInterior != null ? car.loadedInterior.transform : null;
            var old = interior != null ? interior.Find(RootName) : null;
            if (old == null)
                return;
            Object.DestroyImmediate(old.gameObject);
            var result = Attach(car, interior);
            if (result != null)
                Main.Mod.Logger.Log($"{car.LogName()}: {result}");
        }

        /// <summary>Whether <paramref name="livery"/>'s lever sits on the side of its handle's fitting, where the bench's x runs along the fitting.</summary>
        internal static bool OnSide(string livery) =>
            LocomotiveProfiles.For(livery)?.Cab.InjectorSteamSideSeat != null || MakerFitRegistry.TryGetInjectorSteamSideOffset(livery, out _);

        /// <summary>Builds the steam levers in a newly loaded cab interior. Returns a line for the log, or null.</summary>
        public static string Attach(TrainCar car, Transform interior)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            if (car == null || interior == null || interior.Find(RootName) != null || !InjectorRig.TryGet(car, out var rig))
                return null;
            if (!rig.Circuits.Any(c => c.SteamValve != null))
                return null;
            if (S282InjectorCab.TryAttach(car, interior, rig, out var injectorModel))
                return injectorModel;
            var root = new GameObject(RootName).transform;
            root.SetParent(interior, false);
            var notes = new List<string>();
            var regulators = rig.Circuits.Any(c => c.OwnLeverIsSteam) ? CabWaterRegulators.Find(car, interior) : null;
            for (var i = 0; i < rig.Circuits.Count; i++)
            {
                var circuit = rig.Circuits[i];
                if (circuit.SteamValve == null)
                    continue;
                var valve = InjectorValves.For(i, car.carLivery.id);
                var feeders = interior.GetComponentsInChildren<InteractablePortFeeder>(true)
                    .Where(f => f.portId == circuit.Control.id && !f.transform.IsChildOf(root) && !QjStokerCab.HiddenOriginal(f))
                    .ToList();
                if (feeders.Count == 0)
                    notes.Add($"no cab control works '{circuit.Control.id}'");
                // The cab's own handle as the steam valve: a notch a wheel click;
                // for a VR hand, left unnotched (NotchSteamHandles), held where
                // the hand turns it and settled at its notch when let go.
                if (circuit.OwnLeverIsSteam)
                    foreach (var feeder in feeders)
                    {
                        if (SpringFollowsHand.HandsTurnByForce)
                            SpringFollowsHand.HoldNotched(feeder.gameObject, InjectorSpec.SteamNotch);
                        else if (feeder.GetComponent<Patches.NotchScroll>() == null)
                            feeder.gameObject.AddComponent<Patches.NotchScroll>();
                    }
                foreach (var feeder in feeders)
                {
                    if (circuit.FixedWater)
                    {
                        NameSteam(feeder, circuit);
                        var plate = FeedPumpCab.InjectorPlate(interior, feeder.transform);
                        FeedPumpCab.Retext(plate, "INJ STEAM");
                        notes.Add($"'{feeder.name}' fixed lifting" + (plate != null ? ", plate INJ STEAM" : ""));
                        continue;
                    }
                    notes.Add(circuit.OwnLeverIsSteam
                        ? BuildCabRegulator(regulators, car, interior, root, feeder, circuit, valve) ?? BuildWater(car, interior, root, feeder, circuit, valve)
                        : LocomotiveProfiles.For(car.carLivery.id)?.Cab.InjectorDummyWheel is (string Name, float PlateAft) dummy
                            ? BuildWheel(car, interior, root, feeder, circuit, valve, dummy.Name, dummy.PlateAft)
                            : Build(car, interior, root, feeder, circuit, valve));
                }
            }
            CabWaterRegulators.Finish(regulators, root);
            return (rig.Circuits.Any(c => c.OwnLeverIsSteam) ? "injector water regulators: " : "injector steam levers: ") + string.Join("; ", notes);
        }

        // The cab's own water regulator made to work, where it models one; the
        // stock handle the steam valve, its plate reading so. Null where the
        // cab has none on that side.
        private static string BuildCabRegulator(CabWaterRegulators.Cab cab, TrainCar car, Transform interior, Transform root, InteractablePortFeeder feeder,
            InjectorCircuit circuit, StokerJetControls.Valve valve)
        {
            if (valve == InjectorValves.Water && LocomotiveProfiles.For(car.carLivery.id)?.Cab.RightWaterWheel is (string Name, Vector3 Plate) wheel
                && CabWaterRegulators.BuildWheel(wheel.Name, car, interior, root, feeder, circuit, valve))
            {
                NameSteam(feeder, circuit);
                var at = CabFrame.Of(car).TransformPoint(wheel.Plate);
                return $"'{valve.Id}' on '{wheel.Name}' beside '{feeder.name}'"
                       + Plates(interior, feeder.transform, root, at, Quaternion.identity, "INJ STEAM", "INJ WATER");
            }
            var note = CabWaterRegulators.Build(cab, car, interior, root, feeder, circuit, valve);
            if (note == null)
                return null;
            NameSteam(feeder, circuit);
            var plate = FeedPumpCab.InjectorPlate(interior, feeder.transform);
            if (plate != null)
                FeedPumpCab.Retext(plate, "INJ STEAM");
            return note + (plate != null ? ", plate INJ STEAM" : "");
        }

        private static void NameSteam(InteractablePortFeeder feeder, InjectorCircuit circuit)
        {
            var label = $"{Side(circuit)}injector steam";
            label = char.ToUpperInvariant(label[0]) + label.Substring(1);
            var hover = feeder.GetComponent<HoverName>() ?? feeder.gameObject.AddComponent<HoverName>();
            hover.Source = () => SteamHover(circuit, label);
        }

        // Cabs whose own injector handles were set to step, once a session.
        private static readonly HashSet<GameObject> Notched = new HashSet<GameObject>();

 public static string NotchSteamHandles(TrainCar car, InjectorRig rig)
        {
            var prefab = car != null && car.carLivery != null ? car.carLivery.interiorPrefab : null;
            var steam = rig != null ? rig.Circuits.Where(c => c.OwnLeverIsSteam && c.SteamValve != null).Select(c => c.SteamValve.id).ToList() : null;
            if (prefab == null || steam == null || steam.Count == 0 || !Notched.Add(prefab))
                return null;
            var notched = new List<string>();
            var byHand = SpringFollowsHand.HandsTurnByForce;
            foreach (var feeder in prefab.GetComponentsInChildren<InteractablePortFeeder>(true).Where(f => steam.Contains(f.portId)))
            {
                var rotary = feeder.GetComponent<DV.CabControls.Spec.Rotary>();
                var lever = feeder.GetComponent<DV.CabControls.Spec.Lever>();
                if (rotary != null)
                {
                    rotary.useSteppedJoint = true;
                    rotary.notches = InjectorValves.Notches.Length;
                    rotary.scrollWheelUseSpringRotation = true;
                    rotary.scrollWheelHoverScroll = rotary.scrollWheelHoverScroll < 0f ? -1f : 1f;
                    if (byHand)
                        SpringFollowsHand.Unnotch(rotary);
                }
                else if (lever != null)
                {
                    lever.useSteppedJoint = true;
                    lever.steppedValueUpdate = true;
                    lever.notches = InjectorValves.Notches.Length;
                    lever.scrollWheelHoverScroll = lever.scrollWheelHoverScroll < 0f ? -1f : 1f;
                    if (byHand)
                        SpringFollowsHand.Unnotch(lever);
                }
                else
                    continue;
                foreach (var names in feeder.GetComponents<MonoBehaviour>()
                             .Where(c => c.GetType().Name == "PercentageControlNames" || c.GetType().Name == "NotchedControlCustomNames")
                             .ToList())
                    Object.DestroyImmediate(names);
                feeder.gameObject.AddComponent<DV.HUD.NotchedControlCustomNames>().customNames = InjectorValves.Notches;
                notched.Add(feeder.name);
            }
            return notched.Count == 0 ? "no injector steam handles to step"
                : $"injector steam handles {(byHand ? "read" : "step")} {string.Join(", ", InjectorValves.Notches)}" +
                  $"{(byHand ? " (unstepped for VR hands)" : "")}: {string.Join(", ", notched)}";
        }

        // Engines whose cab model has a second injector wheel with nothing
        // behind it beside the working one live in LocomotiveProfiles (Cab.InjectorDummyWheel).
        private const float DummyReach = 0.3f;

        private static string BuildWheel(TrainCar car, Transform interior, Transform root, InteractablePortFeeder feeder, InjectorCircuit circuit,
            StokerJetControls.Valve valve, string dummyName, float plateAft)
        {
            var stock = feeder.transform;
            var stockMesh = stock.GetComponentsInChildren<MeshRenderer>(true)
                .OrderBy(r => Vector3.Distance(Drawn(r), stock.position)).FirstOrDefault();
            var stockAt = stockMesh != null ? Drawn(stockMesh) : stock.position;
            var dummyMeshes = interior.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name.StartsWith(dummyName) && Vector3.Distance(Drawn(r), stockAt) < DummyReach)
                .ToList();
            var source = PrefabHolder(car, interior, stock);
            if (dummyMeshes.Count == 0 || stockMesh == null || source == null || source.Find(stock.name) == null)
                return $"no second wheel '{dummyName}' to work beside '{feeder.name}'; " + Build(car, interior, root, feeder, circuit, valve);
            var dummy = dummyMeshes.OrderBy(r => Vector3.Distance(Drawn(r), stockAt)).First();
            var dummyAt = Drawn(dummy);
            var dummies = dummyMeshes.Where(r => Vector3.Distance(Drawn(r), dummyAt) < DummyReach).ToList();

            var frame = new GameObject(valve.Id).transform;
            frame.gameObject.SetActive(false);
            frame.SetParent(root, false);
            var holder = Object.Instantiate(source.gameObject, frame, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            var control = holder.Find(stock.name);
            // Turned as the working wheel, and set where the dummy is drawn.
            holder.rotation = stock.parent.rotation;
            var cloneMesh = control.GetComponentsInChildren<MeshRenderer>(true)
                .OrderBy(r => Vector3.Distance(Drawn(r), control.position)).FirstOrDefault();
            if (cloneMesh != null)
                holder.position += dummyAt - Drawn(cloneMesh);
            // The copy carries the other side's wheel too: that goes.
            var cloneAt = cloneMesh != null ? Drawn(cloneMesh) : control.position;
            foreach (var far in holder.GetComponentsInChildren<MeshRenderer>(true).Where(r => Vector3.Distance(Drawn(r), cloneAt) > DummyReach).ToList())
            {
                far.enabled = false;
                foreach (var collider in far.GetComponents<Collider>())
                    collider.enabled = false;
            }
            foreach (var mesh in dummies)
                mesh.enabled = false;

            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => StokerCab.InputComponents.Contains(c.GetType().Name) || c.GetType().Name == "PercentageControlNames")
                         .ToList())
                Object.DestroyImmediate(input);
            var cloneFeeder = control.GetComponent<InteractablePortFeeder>();
            if (cloneFeeder == null)
            {
                Object.Destroy(frame.gameObject);
                foreach (var mesh in dummies)
                    mesh.enabled = true;
                return $"the copied wheel beside '{feeder.name}' has no feeder";
            }
            cloneFeeder.portId = valve.PortId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(cloneFeeder, circuit.Added);
            control.gameObject.AddComponent<HoverName>().Source = () => SteamHover(circuit, valve);
            if (feeder.GetComponent<HoverName>() == null)
                feeder.gameObject.AddComponent<HoverName>().Source = () => WaterHover(circuit);
            if (LocomotiveProfiles.For(car)?.Cab.Fittings?.InjectorWheel is ModeledFitting iw
                && iw.Source == FittingModelSource.SantaFeBr95
                && SantaFeBr95Fittings.Get(iw.Key) is S282CabFittingsModel.Fitting stays
                && Globals.G.Types.TryGetLivery(SourceLivery, out var donor) && donor.interiorPrefab != null)
                SantaFeBr95Fittings.Mount(car, frame, iw.Key, stays, donor.interiorPrefab.transform);
            frame.gameObject.SetActive(true);
            var move = dummyAt - stockAt;
            var plates = Plates(interior, stock, root, FeedPumpCab.InjectorPlate(interior, stock) is TextMeshPro water
                ? PlateWithBacking(water).position + Vector3.ProjectOnPlane(move, water.transform.forward) - car.transform.forward * plateAft
                : dummyAt, Quaternion.identity);
            var at = car.transform.InverseTransformPoint(dummyAt);
            var stockLocal = car.transform.InverseTransformPoint(stockAt);
            return $"'{valve.Id}' is the second wheel '{dummy.name}' beside '{feeder.name}', the dummy drawn at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m " +
                   $"and the working wheel at ({stockLocal.x:F2}, {stockLocal.y:F2}, {stockLocal.z:F2}) m; a copy of the working wheel: {Where(car, holder)}; " +
                   $"{dummies.Count} dummy meshes hidden" + plates;
        }

        // Each of a copy's meshes, drawn or hidden, and where, for the log.
        private static string Where(TrainCar car, Transform holder) =>
            string.Join(", ", holder.GetComponentsInChildren<MeshRenderer>(true).Select(r =>
            {
                var p = car.transform.InverseTransformPoint(Drawn(r));
                return $"'{r.name}' {(r.enabled && r.gameObject.activeInHierarchy ? "drawn" : "hidden")} at ({p.x:F2}, {p.y:F2}, {p.z:F2})";
            }));

        // Where a mesh is drawn: its bounds' middle, wherever its anchor is.
        private static Vector3 Drawn(MeshRenderer renderer)
        {
            var filter = renderer.GetComponent<MeshFilter>();
            return filter != null && filter.sharedMesh != null
                ? renderer.transform.TransformPoint(filter.sharedMesh.bounds.center)
                : renderer.transform.position;
        }

        // The stock control's holder in the interior's prefab: of holders of
        // the same name and place (the 2901 has two "Right/Injector"), the one
        // set where the live one is.
        internal static Transform PrefabHolder(TrainCar car, Transform interior, Transform stock)
        {
            var prefab = car.carLivery.interiorPrefab != null ? car.carLivery.interiorPrefab.transform : null;
            var live = stock.parent;
            if (prefab == null || live == null || live.parent == null)
                return null;
            var parentPath = PathFrom(interior, live.parent);
            var parent = parentPath == null ? null : parentPath.Length == 0 ? prefab : prefab.Find(parentPath);
            if (parent == null)
                return null;
            return parent.Cast<Transform>()
                .Where(t => t.name == live.name)
                .OrderBy(t => Vector3.Distance(t.localPosition, live.localPosition))
                .FirstOrDefault();
        }

        private static string PathFrom(Transform root, Transform t)
        {
            var names = new List<string>();
            for (; t != null && t != root; t = t.parent)
                names.Add(t.name);
            if (t != root)
                return null;
            names.Reverse();
            return string.Join("/", names);
        }

        private static string Build(TrainCar car, Transform interior, Transform root, InteractablePortFeeder feeder, InjectorCircuit circuit, StokerJetControls.Valve valve)
        {
            var source = Source(interior, out var facing);
            if (source.Holder == null)
                return $"no lever to copy beside '{feeder.name}'";

            // For a VR hand the lever is left unnotched (SpringFollowsHand), so
            // it is copied switched off, to wake once set up: a lever reads
            // whether it steps as it wakes.
            var byHand = SpringFollowsHand.HandsTurnByForce;
            var profileCab = LocomotiveProfiles.For(car.carLivery.id)?.Cab;
            var steamFit = profileCab?.Fittings?.InjectorSteam;
            var cock = steamFit is ModeledFitting sf && sf.Source == FittingModelSource.SantaFeBr95
#if !PUBLIC_RELEASE
                && (!sf.HonorDevOverride || !DevSeats.ContainsKey(car.carLivery.id))
#endif
                ? SantaFeBr95Fittings.Get(sf.Key) : null;
            Transform waking = null;
            var modeled = BoringCabFittings.TryGet(car.carLivery.id, "steam", out var boringCock);
            if (byHand || cock != null || modeled || profileCab?.InjectorSteamMount != null)
            {
                waking = new GameObject(valve.Id).transform;
                waking.gameObject.SetActive(false);
                waking.SetParent(root, false);
            }
            var holder = Object.Instantiate(source.Holder.gameObject, waking != null ? waking : root, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = profileCab?.InjectorSteamMount != null ? source.Holder.name : valve.Id;
            var control = holder.Find(source.Control.name);
            if (profileCab?.InjectorSteamMount is { } mount)
            {
                // Conversions replace the cab. Recreate the assembly before the joint wakes,
                // independent of the water handle, physics pose and active colliders.
                var cab = CabFrame.Of(car);
                waking.SetPositionAndRotation(cab.TransformPoint(mount.Pivot), cab.rotation * Quaternion.Euler(mount.Face));
                var joint = control.GetComponent<DV.CabControls.Spec.Lever>();
                if (joint == null || !BindSteam(control, feeder, circuit, valve, byHand))
                {
                    Object.Destroy(waking.gameObject);
                    return $"no working lever to copy beside '{feeder.name}'";
                }
                // Aim the +X spindle aft and center the full sweep on the gap between the pipes.
                var midpoint = (joint.jointLimitMin + joint.jointLimitMax) / 2f;
                holder.localRotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.AngleAxis(-midpoint, joint.jointAxis)
                                       * Quaternion.Inverse(control.localRotation);
                holder.localPosition = -(holder.localRotation * Vector3.Scale(holder.localScale, control.localPosition));
                var label = Plates(interior, feeder.transform, waking, waking.TransformPoint(mount.Plate),
                    waking.rotation * Quaternion.Inverse(cab.rotation));
                waking.gameObject.SetActive(true);
                return $"'{valve.Id}' on its cab mount by '{feeder.name}'" + label;
            }
            holder.rotation = facing;

            var stock = feeder.transform;
            var local = car.transform.InverseTransformPoint(stock.position);
            var middle = local.x > 0f ? -car.transform.right : car.transform.right;
            var up = car.transform.up;
            // Toward the backhead: the firing frame's forward, the car's on
            // every engine but one fired from the front (FiringFrame).
            var forward = FiringFrame.Of(car).forward;
#if PUBLIC_RELEASE
            var seatedHere = TryProfileSeat(car.carLivery.id, out var seat) || MakerFitRegistry.TryGetInjectorSteamSeat(car.carLivery.id, out seat);
#else
            var seatedHere = DevSeats.TryGetValue(car.carLivery.id, out var seat) || TryProfileSeat(car.carLivery.id, out seat)
                || MakerFitRegistry.TryGetInjectorSteamSeat(car.carLivery.id, out seat);
#endif
            var aim = stock.position + middle * (Across + seat.Move.x) + up * (Up + seat.Move.y);
            var proud = seat.Move.z;
            var fixedSeat = profileCab?.InjectorSteamFixedSeat != null || MakerFitRegistry.TryGetInjectorSteamFixedOffset(car.carLivery.id, out _);
            var fromHandle = profileCab?.InjectorSteamFixedSeat
                ?? (MakerFitRegistry.TryGetInjectorSteamFixedOffset(car.carLivery.id, out var makerFixed) ? makerFixed : Vector3.zero);
            var sideSeat = profileCab?.InjectorSteamSideSeat != null || MakerFitRegistry.TryGetInjectorSteamSideOffset(car.carLivery.id, out _);
            var onSide = profileCab?.InjectorSteamSideSeat
                ?? (MakerFitRegistry.TryGetInjectorSteamSideOffset(car.carLivery.id, out var makerSide) ? makerSide : Vector3.zero);
            var surface = aim;
            var normal = -forward;
            var surfaceName = "none";
            var onBoiler = !fixedSeat && !sideSeat && TryFindBackhead(car, aim - forward * LookFrom, forward, out surface, out normal, out surfaceName);
            if (!onBoiler)
            {
                surface = aim;
                normal = -forward;
            }
            if (sideSeat)
            {
                // On the fitting's side toward the cab's middle, facing it.
                surface = stock.position + middle * onSide.x + up * (onSide.y + seat.Move.y) + forward * (onSide.z + seat.Move.x);
                normal = middle;
            }

            var shape = Shape(holder, control);
            var upOnFace = Vector3.ProjectOnPlane(up, normal).normalized;
            var across = Vector3.Cross(upOnFace, normal);
            var turns = seatedHere ? seat.Turns : SeatTurns;
            var extra = Quaternion.AngleAxis(turns.x, upOnFace)
                        * Quaternion.AngleAxis(turns.y, across)
                        * Quaternion.AngleAxis(turns.z, normal);
            holder.rotation = extra * Quaternion.LookRotation(normal, upOnFace) * Quaternion.Inverse(Quaternion.LookRotation(shape.Face, shape.Handle));
            holder.position = surface + normal * (Back(holder, -normal) - proud);
            if (fixedSeat)
                holder.position += stock.position + middle * fromHandle.x + up * fromHandle.y + forward * fromHandle.z - control.position;
            if (cock != null)
            {
                var donor = source.Holder.parent.parent; // Right/Sand in the S282 interior prefab
                var stand = SantaFeBr95Fittings.Mount(car, root, steamFit.Value.Key, cock, donor);
                // Sander lever swings about local +X. Point it aft so the handle
                // travels inboard in front of the gland, away from the blower.
                holder.rotation = stand.rotation * Quaternion.Euler(0f, 90f, 0f);
                holder.position += stand.position - control.position;
                foreach (var target in holder.GetComponentsInChildren<SphereCollider>(true))
                    target.radius = .065f;
                SantaFeBr95Fittings.Label(stand, donor, cock.Plate);
            }
            if (!BindSteam(control, feeder, circuit, valve, byHand))
            {
                Object.Destroy(waking != null ? waking.gameObject : holder.gameObject);
                return $"the copied lever beside '{feeder.name}' has no feeder";
            }
            if (waking != null)
                waking.gameObject.SetActive(true);

            if (cock != null)
            {
                FeedPumpCab.Retext(FeedPumpCab.InjectorPlate(interior, stock), "INJ WATER");
                return $"'{valve.Id}' on the BR95's bolted steam cock";
            }

            string plates;
            if (modeled)
            {
                // The donor's local X is the spindle. Keep the casting, pipe
                // runs and nameplate with its fixed holder through lever travel.
                BoringCabFittings.Mount(boringCock, root, control.position,
                    Quaternion.LookRotation(-holder.right, holder.up));
                var water = FeedPumpCab.InjectorPlate(interior, stock);
                if (water != null)
                    FeedPumpCab.Retext(water, "INJ WATER");
                plates = ", INJ STEAM on its cock";
            }
            else
            {
                // Just under the housing, flat against its mounting surface.
                // Turn the plate with any extra turn applied on the seating bench.
                var bottom = Reach(holder, -upOnFace);
                var plateAt = holder.position - upOnFace * (bottom + PlateGap) - normal * (Back(holder, -normal) - PlateProud);
                plates = Plates(interior, stock, root, plateAt,
                    Quaternion.AngleAxis(turns.x - SeatTurns.x, upOnFace) * Quaternion.FromToRotation(-forward, normal));
            }
            // Add the fixed bearing after measuring the moving handle and its label.
            if (steamFit is ModeledFitting qjFit && qjFit.Source == FittingModelSource.Qj && onBoiler)
                QjStokerCab.Mount(holder, source.Holder.root, qjFit.Key, control.localPosition);
            var at = car.transform.InverseTransformPoint(control.position);
            var handle = car.transform.InverseTransformPoint(stock.position);
            return $"'{valve.Id}' {(onBoiler ? $"on the backhead ('{surfaceName}')" : fixedSeat ? "on its fixed seat" : sideSeat ? "on the side of its handle's fitting" : "beside (no backhead found)")} by '{feeder.name}' (its handle at ({handle.x:F2}, {handle.y:F2}, {handle.z:F2}) m) " +
                   $"at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m, " +
                   $"a copy of the S282's sander lever" + plates;
        }

        private static bool BindSteam(Transform control, InteractablePortFeeder feeder, InjectorCircuit circuit,
            StokerJetControls.Valve valve, bool byHand)
        {
            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => StokerCab.InputComponents.Contains(c.GetType().Name)
                                     || c.GetType().Name == "PercentageControlNames" || c.GetType().Name == "NotchedControlCustomNames")
                         .ToList())
                Object.DestroyImmediate(input);
            var spec = control.GetComponent<DV.CabControls.Spec.Lever>();
            if (spec != null)
            {
                spec.notches = InjectorValves.Notches.Length;
                spec.useSteppedJoint = true;
                spec.steppedValueUpdate = true;
                spec.scrollWheelHoverScroll = 1f;
                if (byHand)
                {
                    SpringFollowsHand.Unnotch(spec);
                    SpringFollowsHand.HoldNotched(control.gameObject, InjectorSpec.SteamNotch);
                }
            }
            control.gameObject.AddComponent<DV.HUD.NotchedControlCustomNames>().customNames = InjectorValves.Notches;
            var cloneFeeder = control.GetComponent<InteractablePortFeeder>();
            if (cloneFeeder == null)
                return false;
            cloneFeeder.portId = valve.PortId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(cloneFeeder, circuit.Added);
            control.gameObject.AddComponent<HoverName>().Source = () => SteamHover(circuit, valve);
            if (feeder.GetComponent<HoverName>() == null)
                feeder.gameObject.AddComponent<HoverName>().Source = () => WaterHover(circuit);
            return true;
        }

        // Where a cab's own lever is the injector's steam valve, up on the
        // manifold atop the backhead, and the cab models no water regulator
        // to work (CabWaterRegulators), one is added low by the injector
        // under the footsteps (seats in LocomotiveProfiles.Cab.InjectorWaterSeats).
        private const float WallSearchFrom = 0.25f;
        private const float WallSearch = 1.6f;
        private const float FallbackWall = 1f;

        private static string BuildWater(TrainCar car, Transform interior, Transform root, InteractablePortFeeder feeder, InjectorCircuit circuit, StokerJetControls.Valve valve)
        {
            var source = Source(interior, out _);
            if (source.Holder == null)
                return $"no lever to copy beside '{feeder.name}'";
            // Copied switched off and set in place before it wakes.
            var frame = new GameObject(valve.Id).transform;
            frame.gameObject.SetActive(false);
            frame.SetParent(root, false);
            var holder = Object.Instantiate(source.Holder.gameObject, frame, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = valve.Id;
            var control = holder.Find(source.Control.name);

            // On the cab side the injector is on, low and behind the steam handle, facing in.
            var stock = feeder.transform;
            var local = car.transform.InverseTransformPoint(stock.position);
            var side = local.x < 0f ? -1f : 1f;
            var outward = car.transform.right * side;
            var up = car.transform.up;
            var seat = LocomotiveProfiles.For(car.carLivery.id)?.Cab.InjectorWaterSeats is (Vector2 Right, Vector2 Left) seated
                ? side > 0f ? seated.Right : seated.Left
                : new Vector2(0.5f, 0.9f);
            var deck = InjectorOverflow.TryFindCabFloor(car, out var floor) ? floor : local.y - 1.6f;
            var looking = car.transform.TransformPoint(new Vector3(side * WallSearchFrom, deck + seat.x, local.z - seat.y));
            var onWall = CabRay.TryHit(car, looking, outward, WallSearch, out var toWall, out var wall);
            if (!onWall)
                toWall = FallbackWall - WallSearchFrom;
            var normal = -outward;
            var surface = looking + outward * toWall;

            var shape = Shape(holder, control);
            var turns = SeatTurns;
            var across = Vector3.Cross(up, normal);
            var extra = Quaternion.AngleAxis(turns.x, up) * Quaternion.AngleAxis(turns.y, across) * Quaternion.AngleAxis(turns.z, normal);
            holder.rotation = extra * Quaternion.LookRotation(normal, up) * Quaternion.Inverse(Quaternion.LookRotation(shape.Face, shape.Handle));
            holder.position = surface + normal * Back(holder, -normal);

            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => StokerCab.InputComponents.Contains(c.GetType().Name)
                                     || c.GetType().Name == "PercentageControlNames" || c.GetType().Name == "NotchedControlCustomNames")
                         .ToList())
                Object.DestroyImmediate(input);
            // A regulator turned to any opening, not notched.
            var spec = control.GetComponent<DV.CabControls.Spec.Lever>();
            if (spec != null)
            {
                spec.useSteppedJoint = false;
                spec.steppedValueUpdate = false;
                spec.scrollWheelHoverScroll = 0.1f;
                control.gameObject.AddComponent<SpringFollowsHand>();
            }
            var cloneFeeder = control.GetComponent<InteractablePortFeeder>();
            if (cloneFeeder == null)
            {
                Object.Destroy(frame.gameObject);
                return $"the copied lever beside '{feeder.name}' has no feeder";
            }
            cloneFeeder.portId = valve.PortId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(cloneFeeder, circuit.Added);
            control.gameObject.AddComponent<HoverName>().Source = () => WaterHover(circuit);
            var steamLabel = $"{Side(circuit)}injector steam";
            steamLabel = char.ToUpperInvariant(steamLabel[0]) + steamLabel.Substring(1);
            if (feeder.GetComponent<HoverName>() == null)
                feeder.gameObject.AddComponent<HoverName>().Source = () => SteamHover(circuit, steamLabel);
            frame.gameObject.SetActive(true);

            var bottom = Reach(holder, -up);
            var plateAt = holder.position - up * (bottom + PlateGap) - normal * (Back(holder, -normal) - PlateProud);
            var plates = Plates(interior, stock, root, plateAt, Quaternion.FromToRotation(-car.transform.forward, normal), "INJ STEAM", "INJ WATER");
            var at = car.transform.InverseTransformPoint(control.position);
            return $"'{valve.Id}' on the {(side < 0f ? "left" : "right")} wall ({(onWall ? $"'{wall.name}'" : "not found; guessed")}) " +
                   $"for '{feeder.name}', the steam valve (its handle at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m), at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m, " +
                   $"{seat.x:F2} m above the deck at {deck:F2} m, a copy of the S282's sander lever" + plates;
        }

        // The lever to copy: the S282's sander lever, facing as it does on the
        // S282's backhead, square to the cab.
        private static (Transform Holder, Transform Control) Source(Transform interior, out Quaternion facing)
        {
            facing = interior.rotation;
            if (!Globals.G.Types.TryGetLivery(SourceLivery, out var s282) || s282.interiorPrefab == null)
                return default;
            var s282Root = s282.interiorPrefab.transform;
            var holder = s282Root.Find(SanderHolder);
            var control = holder != null ? holder.Find(SanderControl) : null;
            if (holder == null || control == null || control.GetComponent<InteractablePortFeeder>() == null)
                return default;
            facing = interior.rotation * (Quaternion.Inverse(s282Root.rotation) * holder.rotation);
            return (holder, control);
        }

        // The boiler's backhead in front of a point: the first surface of this
        // car facing back at it, passing over the cab's controls.
        private static bool TryFindBackhead(TrainCar car, Vector3 from, Vector3 forward, out Vector3 point, out Vector3 normal) =>
            TryFindBackhead(car, from, forward, out point, out normal, out _);

        private static bool TryFindBackhead(TrainCar car, Vector3 from, Vector3 forward, out Vector3 point, out Vector3 normal, out string surface)
        {
            point = from;
            normal = -forward;
            surface = "none";
            // In each collider's own physics pose, the hit back where it is
            // drawn (CabRay): a moving car's body, transform and interior
            // are in three places.
            foreach (var hit in CabRay.CastAll(car, from, forward, BackheadSearch))
            {
                var collider = hit.Collider;
                if (Vector3.Dot(hit.Normal, -forward) < 0.7f
                    || collider.GetComponentInParent<ControlImplBase>() != null || collider.GetComponentInParent<InteractablePortFeeder>() != null
                    || Ours(collider.transform) || collider.GetComponentInParent<SimControlBinder>() != null)
                    continue;
                point = hit.Point;
                normal = hit.Normal;
                surface = collider.name;
                return true;
            }
            return false;
        }

        // Part of the steam levers already built: their root sits in the interior,
        // not at the top of the car.
        private static bool Ours(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name == RootName)
                    return true;
            return false;
        }

        // The lever's shape in its holder's frame, before it is turned: the
        // quadrant housing is thinnest through its face, which faces away
        // from the handle's pivot side; the handle is the longest reach, from
        // the pivot toward the meshes' middle.
        private static (Vector3 Face, Vector3 Handle) Shape(Transform holder, Transform control)
        {
            var bounds = new Bounds();
            var any = false;
            foreach (var filter in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                    continue;
                var b = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = holder.InverseTransformPoint(filter.transform.TransformPoint(new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z)));
                    if (!any)
                        bounds = new Bounds(corner, Vector3.zero);
                    else
                        bounds.Encapsulate(corner);
                    any = true;
                }
            }
            if (!any)
                return (Vector3.back, Vector3.up);
            var size = bounds.size;
            var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
            var order = Enumerable.Range(0, 3).OrderBy(i => size[i]).ToArray();
            var thin = axes[order[0]];
            var longest = axes[order[2]];
            var pivot = holder.InverseTransformPoint(control.position);
            var toMiddle = bounds.center - pivot;
            var handle = Vector3.Dot(toMiddle, longest) >= 0f ? longest : -longest;
            // The handle stands in front of the housing: the face is the side of
            // the thin axis the pivot sits on, away from the housing's back.
            var face = Vector3.Dot(pivot - bounds.center, thin) >= 0f ? thin : -thin;
            return (face, handle);
        }

        private static float Reach(Transform holder, Vector3 along) => Back(holder, along);

        // How far the lever's meshes reach from its origin along a direction (into the backhead), in m.
        private static float Back(Transform holder, Vector3 into)
        {
            var back = 0f;
            foreach (var filter in holder.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                    continue;
                var bounds = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = filter.transform.TransformPoint(new Vector3(
                        (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                        (i & 4) == 0 ? bounds.min.z : bounds.max.z));
                    back = Mathf.Max(back, Vector3.Dot(corner - holder.position, into));
                }
            }
            return back;
        }

        // The stock control's plate reads INJ WATER, and a copy beside the
        // steam lever INJ STEAM. Returns a note for the log.
        private static string Plates(Transform interior, Transform stock, Transform root, Vector3 at, Quaternion turn,
            string stockText = "INJ WATER", string addedText = "INJ STEAM")
        {
            var plate = FeedPumpCab.InjectorPlate(interior, stock);
            if (plate == null)
                return ", no plate found";
            FeedPumpCab.Retext(plate, stockText);
            var source = PlateWithBacking(plate);
            var copy = Object.Instantiate(source.gameObject, root, true);
            CopiedMaterials.Own(copy);
            copy.name = "label " + addedText;
            copy.transform.SetPositionAndRotation(at, turn * source.rotation);
            FeedPumpCab.Retext(copy.GetComponentInChildren<TextMeshPro>(true), addedText);
            return $", plates {stockText} and {addedText}" + (source == plate.transform ? " (its backing not found)" : "");
        }

        private static Transform PlateWithBacking(TextMeshPro text)
        {
            var t = text.transform.parent;
            for (var i = 0; i < 2 && t != null; i++, t = t.parent)
            {
                var backing = t.GetComponent<MeshRenderer>();
                if (backing != null && t.GetComponent<TextMeshPro>() == null)
                    return t;
            }
            t = text.transform.parent;
            for (var i = 0; i < 2 && t != null; i++, t = t.parent)
            {
                var beside = t.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.GetComponent<TextMeshPro>() == null && r.GetComponent<TMP_SubMesh>() == null).ToList();
                if (beside.Count == 1 && Vector3.Distance(Drawn(beside[0]), text.transform.position) < BackingReach)
                    return t;
            }
            return text.transform;
        }

        private const float BackingReach = 0.1f;

        private static string Side(InjectorCircuit circuit) => string.IsNullOrEmpty(circuit.Name) ? "" : circuit.Name + " ";

        internal static string SteamHover(InjectorCircuit circuit, StokerJetControls.Valve valve) => SteamHover(circuit, valve.Label);

        internal static string SteamHover(InjectorCircuit circuit, string label)
        {
            var position = InjectorValves.Position(circuit.SteamValve.Value);
            var flow = circuit.Flow;
            var hint = flow.State switch
            {
                InjectorState.Off when flow.Overflow > 0f => "water running out of the overflow: steam to Prime, or shut the water",
                InjectorState.Off when circuit.FixedWater => "fixed lifting, turn to Prime to lift water",
                InjectorState.Off => "shut",
                InjectorState.Priming => "priming: it picks up as the overflow quiets",
                InjectorState.Working when circuit.SteamValve.Value < InjectorSpec.SteamFeedFrom => "picked up: steam to Feed",
                InjectorState.Working when circuit.FixedWater => $"feeding {Readout.Mass(flow.WaterIn)}/s (fixed lifting)",
                InjectorState.Working => $"feeding {Readout.Mass(flow.WaterIn)}/s; the water valve sets it",
                InjectorState.Hot => "hot: hold it at Prime to cool it",
                InjectorState.LowPressure => "waiting for pressure",
                InjectorState.NoWater when circuit.TenderValveShut => "no water: open the tender water valve",
                InjectorState.NoWater when circuit.WaterValve?.Value <= InjectorSpec.OpenThreshold => "no water: open the water valve first",
                InjectorState.NoWater => "the tender is dry",
                _ => "the jet broke: steam Off, then prime it again",
            };
            return $"{label}: {position} ({hint})";
        }

        internal static string WaterHover(InjectorCircuit circuit)
        {
            var flow = circuit.Flow;
            var text = $"{Side(circuit)}injector water: {circuit.WaterValve.Value:P0} open" +
                       (circuit.TenderValveShut ? ", the tender valve shut"
                           : flow.State == InjectorState.Working ? $", feeding {Readout.Mass(flow.WaterIn)}/s" : flow.Overflow > 0f ? ", running at the overflow" : "");
            return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }
    }
}
