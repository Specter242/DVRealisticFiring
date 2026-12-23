using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DV;
using DV.CabControls;
using DV.Simulation.Ports;
using DV.ThingTypes;
using DV.Utils;
using LocoSim.Implementations;
using RealisticFiring.Sim;
using TMPro;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Puts the stoker's jet manifold in the cab beside the loco's own stoker
    /// valve on the fireman's side (the left, car −X, as on the stock locos;
    /// the Hudson has a stoker valve on each side): a header pipe with six
    /// valve bodies, each carrying a working handwheel cloned from the stock
    /// S282's blower valve, laid out like an arrow pointing down (master jet
    /// on top; back jets, front jets, fine-coal jet below), with label plates
    /// cloned from the S282's. Each wheel works its jet's control port, which
    /// the game saves. The manifold belongs to the cab interior, so it is
    /// rebuilt every time the interior loads.
    /// </summary>
    internal static class StokerCab
    {
        internal const string SourceLivery = "LocoS282A";
        internal const string SourceValve = "Left/Valves/Blower";
        internal const string SourceControl = "C_Blower";
        internal const string SourceLabel = "LocoS282A_Interior_Labels/Blower/Label_RM_1";

        internal const string SourceLever = "Right/CylinderCock";
        internal const string SourceLeverControl = "C_CylinderCock";

        // Looked for straight down from this point, in the manifold's frame;
        // the pivot sits this far above the floor, as on the S282.
        private static readonly Vector3 LeverAbove = new Vector3(0f, -0.3f, -0.3f);
        private const float FloorSearch = 2.5f;
        private const float FallbackDrop = 0.9f;
        private const float PivotAboveFloor = 0.05f;

        // The label is a plate lying flat on the floor, face up, in line with
        // the lever, aft of its foot, between it and the fireman standing
        // behind it, so the handle never hides it, in m. (The plate's face
        // stands about 1.7 cm proud of its origin.)
        private const float LabelAft = 0.22f;
        private const float LabelAboveFloor = 0.003f;
        private const float FloorLabelScale = 1.4f;
        private static readonly string[] LeverNotches = { "Reverse", "Neutral", "Forward" };

        // What the manifold is placed from: the loco's own stoker valve on the
        // fireman's side, or, on a loco fitted with the mod's stoker, the
        // anchor port listed in LocomotiveProfiles.
        private const string StokerPort = "stokerControl.EXT_IN";

        // The stoker engine's own wheel, above the master jet, on locos fitted
        // with the mod's stoker.
        private static readonly Vector2 EngineAt = new Vector2(0f, 0.135f);
        private const float EngineHeaderTop = 0.165f;
        internal const string RootName = "[RealisticFiring stoker manifold]";

        // The blower's own keys and joystick axis; the clones have none.
        internal static readonly string[] InputComponents =
        {
            "AnalogSetValueJoystickInput",
            "ToggleValueKeyboardInput",
            "MouseScrollKeyboardInput",
        };

        private static readonly (Vector2 At, string Plate)[] Layout =
        {
            (new Vector2(0f, 0.05f), "MASTER"),
            (new Vector2(-0.07f, -0.12f), "L BACK"),
            (new Vector2(0.07f, -0.12f), "R BACK"),
            (new Vector2(-0.07f, -0.035f), "L FRONT"),
            (new Vector2(0.07f, -0.035f), "R FRONT"),
            (new Vector2(0f, -0.205f), "FINES"),
        };

        private const float HeaderDepth = 0.035f;
        private const float HeaderRadius = 0.017f;
        private const float BranchRadius = 0.011f;
        private const float BodyRadius = 0.014f;
        private const float BodyFront = -0.004f;
        private const float WheelDepth = -0.012f;
        private const float HeaderBottom = -0.235f;
        private const float HeaderTop = 0.08f;
        private const float LabelDrop = 0.044f;
        private const float LabelScale = 0.75f;

        private const float HangerRadius = 0.0025f;
        private const float HangerDepth = BodyFront + 0.001f;
        private const float HangerIntoBody = 0.005f;

        /// <summary>
        /// Where a loco's manifold sits, from its fireman's stoker valve mount:
        /// across (toward the middle of the cab), up, and out (into the panel),
        /// in cm, in the mount's frame; then turned and tilted from the mount's
        /// facing, in degrees. It always stands upright.
        /// </summary>
        internal readonly struct Placement
        {
            public Placement(Vector3 offsetCm, float turn, float tilt)
            {
                OffsetCm = offsetCm;
                Turn = turn;
                Tilt = tilt;
            }

            public Vector3 OffsetCm { get; }
            public float Turn { get; }
            public float Tilt { get; }
        }

        // Per-locomotive manifold placements, lever moves, valve copy paths,
        // and supply pipe heights live in LocomotiveProfiles.

        // Where the copy's wheel sits on the manifold's face, below the
        // fine-coal jet and its plate, in m.
        private static readonly Vector2 CopiedValveAt = new Vector2(0f, -0.34f);

        private static readonly Placement DefaultPlacement = new Placement(new Vector3(18f, 0f, 0f), 0f, 0f);

        // Seats set this session on the seating bench (SeatingBench, a
        // development tool), by livery: they come before the profiles and are
        // never saved.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, Placement> DevPlacements = new Dictionary<string, Placement>();
        internal static readonly Dictionary<string, Vector3> DevLeverMoves = new Dictionary<string, Vector3>();
#endif

        /// <summary>Where the manifold sits for <paramref name="livery"/>: the bench's seat, the profile's, or the default.</summary>
        internal static Placement PlacementFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.StokerManifold is Placement known ? known
            : MakerFitRegistry.TryGetStokerManifold(livery, out var maker) ? maker
#else
            DevPlacements.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.StokerManifold is Placement known ? known
            : MakerFitRegistry.TryGetStokerManifold(livery, out var maker) ? maker
#endif
            : DefaultPlacement;

        /// <summary>
        /// Where the manifold sits on <paramref name="car"/>: in a cab laid out for two (the S282's two-person cab),
        /// its profile's seat for that layout; otherwise as <see cref="PlacementFor(string)"/>.
        /// </summary>
        internal static Placement PlacementFor(TrainCar car) =>
            S282TwoPersonCab.Applies(car) && LocomotiveProfiles.For(car.carLivery.id)?.Cab.StokerManifoldTwoPerson is Placement two
                ? two
                : PlacementFor(car.carLivery.id);

        /// <summary>The operating lever's move on <paramref name="car"/>, as <see cref="PlacementFor(TrainCar)"/>.</summary>
        internal static Vector3 LeverMoveFor(TrainCar car) =>
            S282TwoPersonCab.Applies(car) && LocomotiveProfiles.For(car.carLivery.id)?.Cab.StokerLeverMoveTwoPerson is Vector3 two
                ? two
                : LeverMoveFor(car.carLivery.id);

        /// <summary>Where the operating lever moves from its place under the manifold, for <paramref name="livery"/>, in the car frame, m.</summary>
        internal static Vector3 LeverMoveFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.StokerLeverMove is Vector3 seated ? seated
            : MakerFitRegistry.TryGetStokerLever(livery, out var maker) ? maker
#else
            DevLeverMoves.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.StokerLeverMove is Vector3 seated ? seated
            : MakerFitRegistry.TryGetStokerLever(livery, out var maker) ? maker
#endif
            : Vector3.zero;

        private const float SupplyRadius = 0.014f;
        private const float SupplySearch = 0.6f;
        private const float SupplyInto = 0.02f;
        private const float PlateInto = 0.003f;
        private const float FlangeRadius = 0.03f;
        private const float FlangeThickness = 0.012f;

        private static readonly Dictionary<TrainCar, Transform> Interiors = new Dictionary<TrainCar, Transform>();
        private static readonly Dictionary<TrainCar, string> CheckedGuids = new Dictionary<TrainCar, string>();
        private static Mesh cylinder;
        private static Material steel;

        internal static void TrackInterior(TrainCar car, Transform interior)
        {
            Interiors[car] = interior;
            CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);
        }

        internal static void Untrack(TrainCar car)
        {
            Interiors.Remove(car);
            CheckedGuids.Remove(car);
        }

        internal static bool AnyGuidChanged()
        {
            foreach (var car in Interiors.Keys)
            {
                if (car == null || car.loadedInterior == null)
                    continue;
                CheckedGuids.TryGetValue(car, out var prev);
                if (!System.String.Equals(prev, Upgrades.Fittings.CarGuidOf(car), System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds the manifold in a newly loaded cab interior. Returns a line for
        /// the log, or null when the loco has no stoker jet controls.
        /// </summary>
        public static string Attach(TrainCar car, Transform interior)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            // An S282 converted to oil fires through its burner, not a stoker (S282OilCab).
            if (car == null || interior == null || interior.Find(RootName) != null || !Main.Settings.ShowStokerJetValves || S282OilCab.IsConverted(car))
                return null;
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            // Looked for by its component first: the port lookup logs an error for every loco without it.
            if (flow == null || !flow.OrderedSimComps.Any(c => c != null && c.id == StokerJetControls.Master.Id)
                || !flow.TryGetPort(StokerJetControls.Master.PortId, out _))
                return null;
            // The S282's stoker not yet bought: no manifold, until it is (EnsureBuilt).
            if (!Fitted(flow))
            {
                TrackInterior(car, interior);
                return "the stoker is not fitted (an upgrade at a career manager): no manifold in the cab";
            }

            var cabProfile = LocomotiveProfiles.For(car.carLivery.id)?.Cab;
            if (cabProfile?.StokerModel?.UsesQjBank == true)
            {
                TrackInterior(car, interior);
                return QjStokerCab.Attach(car, interior, flow);
            }

            // The anchor valve on the fireman's side: the one furthest to the left.
            var anchorPort = cabProfile?.StokerAnchorPort
                ?? (MakerFitRegistry.TryGetStokerAnchorPort(car.carLivery.id, out var makerAnchor) ? makerAnchor : StokerPort);
            var anchor = interior.GetComponentsInChildren<InteractablePortFeeder>(false)
                .Where(f => f.portId == anchorPort)
                .Select(f => f.transform)
                .OrderBy(t => car.transform.InverseTransformPoint(t.position).x)
                .FirstOrDefault();
            if (anchor == null)
                return $"no valve working '{anchorPort}' in the cab to place the manifold by; the jets stay at their settings";
            if (!Globals.G.Types.TryGetLivery(SourceLivery, out var livery) || livery.interiorPrefab == null)
                return $"no {SourceLivery} cab to take valves from; the jets stay at their settings";
            var sourceValve = livery.interiorPrefab.transform.Find(SourceValve);
            var sourceControl = sourceValve != null ? sourceValve.Find(SourceControl) : null;
            if (sourceControl == null)
                return $"no '{SourceValve}/{SourceControl}' in the {SourceLivery} cab; the jets stay at their settings";
            var sourceLabel = livery.interiorPrefab.transform.Find(SourceLabel);

            TrackInterior(car, interior);

            var twoPerson = S282TwoPersonCab.Applies(car);
            if (S282ManifoldModel.TryLoad(car.carLivery.id, twoPerson, out var model))
                return AttachModel(car, interior, flow, livery, anchor, sourceValve, sourceControl, sourceLabel, model, twoPerson);

            // Built inactive, so nothing wakes before it is posed and rewired.
            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(interior, false);
            var tracer = root.AddComponent<ManifoldTracer>();
            tracer.Car = car;
            tracer.TwoPerson = S282TwoPersonCab.Applies(car);
            // The wheel spins as it turns; its mount doesn't.
            var mount = anchor.parent != null ? anchor.parent : anchor;
            var frame = root.transform;
            var placement = PlacementFor(car);
            PlaceByValve(car, mount, frame, placement);
            var offset = placement.OffsetCm;

            // Only an engine fitted with the mod's stoker has it; the lookup logs an error for any other.
            Port enginePort = null;
            var engine = flow.OrderedSimComps.Any(c => c != null && c.id == StokerJetControls.Engine.Id)
                         && flow.TryGetPort(StokerJetControls.Engine.PortId, out enginePort);
            BuildPipes(frame, engine);
            var supply = cabProfile?.StokerSupplyPipeAt is float supplyAt
                ? BuildSupplyPipe(frame, car, supplyAt)
                : MakerFitRegistry.TryGetStokerSupplyPipeAt(car.carLivery.id, out var makerSupplyAt)
                    ? BuildSupplyPipe(frame, car, makerSupplyAt)
                    : null;
            var labels = 0;
            Transform plateFacing = null;
            if (engine)
            {
                var control = PlaceWheel(sourceValve, frame, new Vector3(EngineAt.x, EngineAt.y, WheelDepth), StokerJetControls.Engine, enginePort);
                control.GetComponent<HoverName>().Source = () => StokerHover(car, StokerJetControls.Engine);
                if (HangLabel(sourceControl, sourceLabel, control, frame, EngineAt, "STOKER"))
                    labels++;
            }
            for (var i = 0; i < Layout.Length; i++)
            {
                var valve = StokerJetControls.Valves[i];
                if (!flow.TryGetPort(valve.PortId, out var port))
                    continue;
                var at = Layout[i].At;
                var control = PlaceWheel(sourceValve, frame, new Vector3(at.x, at.y, WheelDepth), valve, port);
                control.GetComponent<HoverName>().Source = () => StokerHover(car, valve);
                plateFacing = control;
                if (HangLabel(sourceControl, sourceLabel, control, frame, at, Layout[i].Plate))
                    labels++;
            }

            var lever = flow.TryGetPort(StokerJetControls.Reverse.PortId, out var leverPort)
                ? PlaceLever(livery.interiorPrefab.transform, frame, leverPort, car, sourceControl, sourceLabel)
                : null;

            var copied = !engine && cabProfile?.StokerValveCopyPath is string copyPath
                ? PlaceStokerValveCopy(car, flow, frame, mount, copyPath, anchorPort, sourceControl, sourceLabel, plateFacing)
                  + RekeyStokerValve(interior, copyPath)
                : null;

            var gauges = StokerGauges.Build(frame, livery.interiorPrefab.transform, car);
            var feedPump = FeedPumpCab.BuildInManifold(car, flow, frame, livery.interiorPrefab.transform, sourceValve, sourceControl, sourceLabel, plateFacing);
            StokerSounds.Attach(car, frame);

            root.SetActive(true);
            S282InteractionAreas.Attach(car, interior);
            gauges.WriteScales();
            feedPump.Gauge?.WriteScales();
            var local = car.transform.InverseTransformPoint(frame.position);
            return $"stoker jet manifold placed by the fireman's '{anchor.name}' at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m in the car frame " +
                   $"(across {offset.x:F1} cm, up {offset.y:F1} cm, out {offset.z:F1} cm from its mount, " +
                   $"turn {placement.Turn:F0}°, tilt {placement.Tilt:F0}°), {Layout.Length + (engine ? 1 : 0)} valves, {labels} labels, {gauges.Count} gauges" +
                   (lever != null ? $", operating lever {lever}" : "") +
                   (supply != null ? $", {supply}" : "") +
                   (copied != null ? $", {copied}" : "") +
                   (feedPump.Note != null ? $"; {feedPump.Note}" : "");
        }

        private static void PlaceByValve(TrainCar car, Transform mount, Transform frame, Placement placement)
        {
            var offset = placement.OffsetCm;
            var facing = mount.rotation * Quaternion.Euler(placement.Tilt, placement.Turn, 0f);
            var into = facing * Vector3.forward;
            var up = Vector3.ProjectOnPlane(car.transform.up, into);
            frame.rotation = Quaternion.LookRotation(into, up.sqrMagnitude > 1e-6f ? up : facing * Vector3.up);
            frame.position = mount.TransformPoint(offset / 100f);
        }

        internal static void AttachLods(Transform frame, Material material, Mesh near, Mesh far, bool twoPerson = false)
        {
            var body = new GameObject("model");
            body.transform.SetParent(frame, false);
            body.AddComponent<MeshFilter>().sharedMesh = near;
            var nearRenderer = body.AddComponent<MeshRenderer>();
            nearRenderer.sharedMaterial = material;
            if (far != null)
            {
                var lod1 = new GameObject("model LOD1");
                lod1.transform.SetParent(frame, false);
                lod1.AddComponent<MeshFilter>().sharedMesh = far;
                var farRenderer = lod1.AddComponent<MeshRenderer>();
                farRenderer.sharedMaterial = material;
                var group = frame.gameObject.AddComponent<LODGroup>();
                group.SetLODs(new[]
                {
                    new LOD(twoPerson ? 0.25f : 0.10f, new Renderer[] { nearRenderer }),
                    new LOD(twoPerson ? 0.02f : 0f, new Renderer[] { farRenderer }),
                });
                group.RecalculateBounds();
            }
        }

        /// <summary>
        /// Seat each cab's manifold and bind its wheels, plates, gauges, operating lever and feed pump.
        /// </summary>
        private static string AttachModel(TrainCar car, Transform interior, SimulationFlow flow, TrainCarLivery livery,
            Transform mountAnchor, Transform sourceValve, Transform sourceControl, Transform sourceLabel, S282ManifoldModel model, bool twoPerson)
        {
            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(interior, false);
            var tracer = root.AddComponent<ManifoldTracer>();
            tracer.Car = car;
            tracer.TwoPerson = twoPerson;
            var frame = root.transform;
            var mount = mountAnchor.parent != null ? mountAnchor.parent : mountAnchor;
            // A cab whose manifold follows its tilted native stoker mount (such as the Hudson), including bench adjustments.
            var followsMount = LocomotiveProfiles.For(car.carLivery.id)?.Cab.StokerModel?.FollowsNativeMount == true;
            var customCab = followsMount || model.IsNorthern;
            if (followsMount)
                PlaceByValve(car, mount, frame, PlacementFor(car));
            else
            {
                frame.localPosition = model.Origin;
                frame.localRotation = model.Turn;
#if !PUBLIC_RELEASE
                if (!twoPerson && DevPlacements.TryGetValue(car.carLivery.id, out var dev))
                {
                    var baseP = LocomotiveProfiles.For(car.carLivery.id)?.Cab.StokerManifold ?? DefaultPlacement;
                    frame.position += mount.TransformVector((dev.OffsetCm - baseP.OffsetCm) / 100f);
                    frame.rotation *= Quaternion.Euler(dev.Tilt - baseP.Tilt, dev.Turn - baseP.Turn, 0f);
                }
#endif
            }

            // The custom castings all use the S282 atlas.
            var material = S282CabFittingsModel.ResolveInteriorMaterial(customCab ? livery.interiorPrefab.transform : interior);
            AttachLods(frame, material, model.Mesh(0), model.Mesh(1), twoPerson);

            Port enginePort = null;
            var engine = flow.OrderedSimComps.Any(c => c != null && c.id == StokerJetControls.Engine.Id)
                         && flow.TryGetPort(StokerJetControls.Engine.PortId, out enginePort);
            var valves = new Dictionary<string, StokerJetControls.Valve>
            {
                ["master"] = StokerJetControls.Valves[0],
                ["leftBack"] = StokerJetControls.Valves[1],
                ["rightBack"] = StokerJetControls.Valves[2],
                ["leftFront"] = StokerJetControls.Valves[3],
                ["rightFront"] = StokerJetControls.Valves[4],
                ["fines"] = StokerJetControls.Valves[5],
            };
            if (engine)
                valves["engine"] = StokerJetControls.Engine;
            int wheels = 0, labels = 0;
            string copied = null;
            Transform plateFacing = null;
            foreach (var anchor in model.Valves)
            {
                if (model.IsNorthern && anchor.Valve == "copy"
                    && LocomotiveProfiles.For(car.carLivery.id)?.Cab.StokerValveCopyPath is string copyPath)
                {
                    copied = PlaceStokerValveCopy(car, flow, frame, mount, copyPath, StokerPort,
                        sourceControl, sourceLabel, frame, anchor) + RekeyStokerValve(interior, copyPath);
                    continue;
                }
                if (!valves.TryGetValue(anchor.Valve, out var valve))
                    continue;
                var port = valve == StokerJetControls.Engine ? enginePort : flow.TryGetPort(valve.PortId, out var p) ? p : null;
                if (port == null)
                    continue;
                // The wheel turns about its stem, facing out along it.
                var seat = new GameObject("seat " + anchor.Valve).transform;
                seat.SetParent(frame, false);
                seat.localPosition = S282ManifoldModel.V(anchor.At);
                seat.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(anchor.Axis));
                var control = PlaceWheel(sourceValve, seat, Vector3.zero, valve, port,
                    anchor.WheelScale ?? model.WheelScale, gripOnly: model.IsNorthern);
                control.GetComponent<HoverName>().Source = () => StokerHover(car, valve);
                wheels++;
                var plate = new GameObject("plate " + anchor.Valve).transform;
                plate.SetParent(frame, false);
                plate.localPosition = S282ManifoldModel.V(anchor.Label);
                plate.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(anchor.LabelFacing));
                plateFacing = plate;
                if (S282ManifoldModel.Plates.TryGetValue(anchor.Valve, out var text)
                    && PlaceLabel(sourceControl, sourceLabel, plate, frame, plate.localPosition,
                        customCab && anchor.Valve == "master" ? "MASTER" : text))
                    labels++;
            }

            var gaugeSeats = S282ManifoldModel.GaugeOrder
                .Select(r => model.Gauges?.FirstOrDefault(g => g.Reading == r))
                .ToList();
            var gauges = gaugeSeats.All(g => g != null)
                ? StokerGauges.Build(frame, livery.interiorPrefab.transform, car, gaugeSeats.Select(g => S282ManifoldModel.V(g.At)).ToList())
                : StokerGauges.Build(frame, livery.interiorPrefab.transform, car);
            var modeledLever = UsesModeledLever(car.carLivery.id);
            Vector3? leverAboveOverride = null;
            if ((!twoPerson && !customCab) || (customCab && !modeledLever))
            {
                var p1 = PlacementFor(car);
                var facing1 = mount.rotation * Quaternion.Euler(p1.Tilt, p1.Turn, 0f);
                var into1 = facing1 * Vector3.forward;
                var up1 = Vector3.ProjectOnPlane(car.transform.up, into1);
                var rot1 = Quaternion.LookRotation(into1, up1.sqrMagnitude > 1e-6f ? up1 : facing1 * Vector3.up);
                var pos1 = mount.TransformPoint(p1.OffsetCm / 100f);
                leverAboveOverride = pos1 + rot1 * LeverAbove + car.transform.TransformVector(LeverMoveFor(car));
            }
            var lever = flow.TryGetPort(StokerJetControls.Reverse.PortId, out var leverPort)
                ? modeledLever
                    ? PlaceModeledLever(livery.interiorPrefab.transform, frame, leverPort, car, sourceControl, sourceLabel, model, material)
                    : PlaceLever(livery.interiorPrefab.transform, frame, leverPort, car, sourceControl, sourceLabel, leverAboveOverride)
                : null;
            var feedPump = FeedPumpCab.BuildInManifold(car, flow, frame, livery.interiorPrefab.transform, sourceValve, sourceControl, sourceLabel, plateFacing,
                cabMaterial: material, plateDepth: model.PlateFront, manifold: model);
            StokerSounds.Attach(car, frame);

            root.SetActive(true);
            S282InteractionAreas.Attach(car, interior);
            gauges.WriteScales();
            feedPump.Gauge?.WriteScales();
            return $"stoker jet manifold (modeled, {model.Place}) at ({frame.localPosition.x:F2}, {frame.localPosition.y:F2}, {frame.localPosition.z:F2}) m in the cab, " +
                   $"{wheels} valves, {labels} labels, {gauges.Count} gauges" +
                   (copied != null ? $", {copied}" : "") +
                   (lever != null ? $", operating lever {lever}" : "") +
                   (feedPump.Note != null ? $"; {feedPump.Note}" : "");
        }

        private static float nextCheck;

        /// <summary>True while the manifold is being rebuilt on purpose (the seating bench).</summary>
        internal static bool Rebuilding { get; private set; }

        /// <summary>Rebuilds the manifold in every loaded cab, as the seating bench moves it.</summary>
        public static void RebuildLoaded()
        {
            Rebuilding = true;
            try
            {
                foreach (var pair in Interiors.ToList())
                {
                    var car = pair.Key;
                    var interior = pair.Value;
                    if (car == null || interior == null || car.loadedInterior == null || car.loadedInterior.transform != interior)
                    {
                        Untrack(car);
                        continue;
                    }
                    var old = interior.Find(RootName);
                    if (old != null)
                        Object.DestroyImmediate(old.gameObject);
                    var result = Attach(car, interior);
                    QjStokerCab.RefreshAttachments(car, interior);
                    if (result != null)
                        Main.Mod.Logger.Log($"{car.LogName()}: {result}");
                }
            }
            finally
            {
                Rebuilding = false;
            }
        }

        /// <summary>
        /// Puts the manifold back in any loaded cab that has lost it, checking
        /// once a second; call every frame.
        /// </summary>
        public static void EnsureBuilt()
        {
            var refit = fittedVersion != Upgrades.Fittings.Version || AnyGuidChanged();
            if (!refit && !CabPreload.FreshCab && Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + 1f;
            fittedVersion = Upgrades.Fittings.Version;
            foreach (var car in Interiors.Keys.ToList())
            {
                if (car == null)
                {
                    Untrack(car);
                    continue;
                }
                var interior = car.loadedInterior != null ? car.loadedInterior.transform : null;
                if (interior == null)
                    continue;
                CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);
                var root = interior.Find(RootName);
                var fitted = Fitted(car.SimController != null ? car.SimController.SimulationFlow : null);
                if (root != null && !fitted)
                {
                    // The upgrade's rule changed in the menu: the stoker comes off.
                    Rebuilding = true;
                    try { Object.DestroyImmediate(root.gameObject); }
                    finally { Rebuilding = false; }
                    Main.Mod.Logger.Log($"{car.ID}: the stoker is no longer fitted; its manifold is taken out of the cab");
                    continue;
                }
                if (root != null && root.GetComponent<ManifoldTracer>() is ManifoldTracer built && built.TwoPerson != S282TwoPersonCab.Applies(car))
                {
                    // The two-person cab bought or taken back: the manifold and its lever move to the other side.
                    Rebuilding = true;
                    try { Object.DestroyImmediate(root.gameObject); }
                    finally { Rebuilding = false; }
                    root = null;
                    Main.Mod.Logger.Log($"{car.ID}: the cab's layout changed; its stoker manifold is rebuilt");
                }
                if (root != null || !fitted)
                    continue;
                var result = Attach(car, interior);
                QjStokerCab.RefreshAttachments(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log(refit ? $"{car.ID}: the stoker fitted; {result}" : $"{car.ID}: the cab had lost its stoker manifold; {result}");
            }
        }

        private static int fittedVersion = -1;

        // Whether the loco's stoker is on it now: the S282's is an upgrade
        // (RealisticStoker.Fitted); every other stoker always is.
        private static bool Fitted(SimulationFlow flow)
        {
            var stoker = flow?.OrderedSimComps.OfType<RealisticStoker>().FirstOrDefault();
            return stoker == null || stoker.Fitted;
        }

        internal static string StokerHover(TrainCar car, StokerJetControls.Valve valve)
        {
            if (!FireboxRegistry.TryGet(car, out var firebox) || !(firebox.LastStoker is Core.StokerFlow flow))
                return valve.Label;
            var bar = valve.Jet switch
            {
                Core.StokerJet.LeftBack => flow.LeftBackPressure,
                Core.StokerJet.RightBack => flow.RightBackPressure,
                Core.StokerJet.LeftFront => flow.LeftFrontPressure,
                Core.StokerJet.RightFront => flow.RightFrontPressure,
                Core.StokerJet.Fines => flow.FinesPressure,
                _ => valve == StokerJetControls.Engine ? flow.EnginePressure : flow.ManifoldPressure,
            };
            return $"{valve.Label} · {ShownUnits.Readout.Pressure(bar)}";
        }

        internal static Transform PlaceWheel(Transform sourceValve, Transform frame, Vector3 at, StokerJetControls.Valve valve, Port port,
            float scale = 1f, bool gripOnly = false)
        {
            var holder = Object.Instantiate(sourceValve.gameObject, frame, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = valve.Id;
            holder.localScale *= scale;
            var control = holder.Find(SourceControl);
            // Keep the physical grip. From above the upper and lower wheels' larger
            // desktop helpers overlap, particularly on the 840's low jet chest.
            var spec = gripOnly ? control.GetComponent<DV.CabControls.Spec.Rotary>() : null;
            if (spec != null && spec.nonVrStaticInteractionArea != null)
            {
                Object.DestroyImmediate(spec.nonVrStaticInteractionArea.gameObject);
                spec.nonVrStaticInteractionArea = null;
            }
            // The wheel turns about the manifold's z, like the stoker valve's.
            holder.rotation = frame.rotation * Quaternion.Inverse(control.localRotation);
            holder.position += frame.TransformPoint(at) - control.position;

            foreach (var input in control.GetComponents<MonoBehaviour>().Where(c => InputComponents.Contains(c.GetType().Name)))
                Object.DestroyImmediate(input);
            var feeder = control.GetComponent<InteractablePortFeeder>();
            feeder.portId = valve.PortId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(feeder, port);
            control.gameObject.AddComponent<HoverName>().Text = valve.Label;
            return control;
        }

        // The operating lever on the floor: the S282's cylinder cock lever with
        // three named notches, working the lever's port. Returns where it
        // went, for the log, or null.
        internal static string PlaceLever(Transform cabPrefab, Transform frame, Port port, TrainCar car, Transform sourceControl, Transform sourceLabel, Vector3? aboveOverride = null)
        {
            var move = LeverMoveFor(car);
            var above = aboveOverride ?? (frame.TransformPoint(LeverAbove) + car.transform.TransformVector(move));
            var qj = LocomotiveProfiles.For(car)?.Cab.StokerModel?.UsesQjBank == true;
            Vector3 floor;
            var onFloor = qj;
            if (qj) floor = QjStokerCab.LeverFloor(car, move);
            else onFloor = TryFindFloor(car, above, out floor);
            if (!onFloor)
                floor = above - car.transform.up * FallbackDrop;

            var holder = BuildFloorLever(cabPrefab, frame, car, floor, StokerJetControls.Reverse.Id,
                StokerJetControls.Reverse.PortId, port, LeverNotches, () => LeverHover(car, port));
            if (holder == null)
                return null;
            PlaceFloorLabel(holder, frame, sourceControl, sourceLabel, car, floor, "STOKER FWD-REV");

            var local = car.transform.InverseTransformPoint(floor);
            return $"on the floor at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m" + (onFloor ? "" : " (no floor found; guessed)");
        }

        private static string LeverHover(TrainCar car, Port port)
        {
            var direction = StokerJetControls.Direction(port.Value);
            var jammed = FireboxRegistry.TryGet(car, out var firebox) && firebox.LastStoker is Core.StokerFlow flow && flow.Jammed;
            return $"{StokerJetControls.Reverse.Label}: {direction}" + (jammed ? " (jammed: reverse to clear)" : "");
        }

        /// <summary>Whether <paramref name="livery"/> uses the modeled stoker reverse handle rather than the stock floor lever.</summary>
        internal static bool UsesModeledLever(string livery) => LocomotiveProfiles.For(livery)?.Cab.StokerModel?.UsesModeledLever == true;

        // Hudson (Locomotive Firing Course, 1944, p. 34): a left-wall pivot with a bent grip.
        // The long arm points aft, so positive travel about -X lowers it into Forward.
        private static string PlaceModeledLever(Transform prefab, Transform frame, Port port, TrainCar car,
            Transform sourceControl, Transform sourceLabel, S282ManifoldModel model, Material material)
        {
            var donor = prefab.Find(SourceLever + "/" + SourceLeverControl);
            if (donor == null || donor.GetComponent<DV.CabControls.Spec.Lever>() == null
                || donor.GetComponent<InteractablePortFeeder>() == null)
                return null;
            var cab = CabFrame.Of(car);
            var stand = new GameObject(StokerJetControls.Reverse.Id).transform;
            stand.SetParent(frame, false);
            // The Northerns have a deck stand and an upright lever, pushed forward to run.
            var upright = model.IsNorthern;
            var pivot = upright ? S282ManifoldModel.V(model.ReversePivot) : HudsonLeverPivot;
            stand.SetPositionAndRotation(cab.TransformPoint(pivot + LeverMoveFor(car)), cab.rotation);
            stand.gameObject.AddComponent<MeshFilter>().sharedMesh = model.Mesh(model.ReverseStand);
            stand.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;

            // Keep the stock lever's input behavior. Only the handle travels with the joint.
            // Keep MeshFilter off control.gameObject itself: Unity initializes a newly added
            // HingeJoint's anchor to MeshFilter.bounds.max.y, which would hinge the lever at its grip.
            var control = Object.Instantiate(donor.gameObject, stand, false).transform;
            CopiedMaterials.Own(control.gameObject);
            control.localPosition = Vector3.zero;
            control.localRotation = Quaternion.identity;
            control.localScale = Vector3.one;
            foreach (var r in control.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
            foreach (var f in control.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(f);
            foreach (var c in control.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            S282InjectorCab.StripHandGuides(control.gameObject);
            var handleVisual = new GameObject("handle") { layer = control.gameObject.layer };
            handleVisual.transform.SetParent(control, false);
            handleVisual.AddComponent<MeshFilter>().sharedMesh = model.Mesh(model.ReverseLever);
            var handle = handleVisual.AddComponent<MeshRenderer>();
            handle.sharedMaterial = material;
            var grip = new GameObject("stoker reverse grip") { layer = control.gameObject.layer };
            grip.transform.SetParent(control, false);
            grip.transform.localPosition = upright ? new Vector3(.063f, .302f, 0f) : new Vector3(.103f, 0f, -.160f);
            grip.AddComponent<BoxCollider>().size = new Vector3(.126f, .048f, .048f);
            var spec = control.GetComponent<DV.CabControls.Spec.Lever>();
            spec.nonVrStaticInteractionArea = null;
            spec.interactionPoint = grip.transform;
            spec.colliderGameObjects = new[] { grip };
            spec.jointAxis = upright ? Vector3.right : Vector3.left;
            spec.useLimits = true;
            spec.jointLimitMin = -26f;
            spec.jointLimitMax = 26f;
            spec.invertDirection = false;
            var highlight = control.GetComponent<HighlightTag>() ?? control.gameObject.AddComponent<HighlightTag>();
            highlight.renderers = new List<Renderer> { handle };
            RewireNotchedLever(control, StokerJetControls.Reverse.PortId, port, LeverNotches, () => LeverHover(car, port));

            if (upright)
            {
                PlaceLabel(sourceControl, sourceLabel, stand, stand, new Vector3(-.042f, -.101f, -.041f),
                    "STOKER FWD-REV", 1.4f);
                return "stoker reverse pedestal on the deck";
            }
            var plate = new GameObject("reverse positions").transform;
            plate.SetParent(stand, false);
            plate.localRotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            PlaceLabel(sourceControl, sourceLabel, plate, stand, new Vector3(-.078f, .104f, -.140f),
                "STOKER   UP REV   DOWN FWD", 2f);
            return "HT reverse valve on the fireman's left wall";
        }

        internal static readonly Vector3 HudsonLeverPivot = new Vector3(-1.496f, 2.469f, -.410f);

        /// <summary>
        /// A floor lever: a copy of the S282's cylinder cock lever standing
        /// upright on <paramref name="floor"/>, swinging fore and aft along the
        /// loco, with the given named notches, working <paramref name="port"/>.
        /// Returns its holder, or null when there is no lever to copy.
        /// </summary>
        internal static Transform BuildFloorLever(Transform cabPrefab, Transform parent, TrainCar car, Vector3 floor,
            string name, string portId, Port port, string[] notches, System.Func<string> hover)
        {
            var source = cabPrefab.Find(SourceLever);
            if (source == null || source.Find(SourceLeverControl) == null)
                return null;

            // Upright on the floor, swinging straight fore and aft along the loco.
            var up = car.transform.up;
            var forward = car.transform.forward;
            var facing = Quaternion.LookRotation(forward, up);
            var holder = Object.Instantiate(source.gameObject, parent, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = name;
            var control = holder.Find(SourceLeverControl);
            holder.rotation = facing * Quaternion.Inverse(control.localRotation);
            holder.position += floor + up * PivotAboveFloor - control.position;
            if (LocomotiveProfiles.For(car)?.Cab.Fittings?.FloorLeverPedestal is ModeledFitting ped && ped.Source == FittingModelSource.Qj)
                QjStokerCab.Mount(holder, cabPrefab, ped.Key, control.localPosition);

            if (!RewireNotchedLever(control, portId, port, notches, hover))
            {
                Object.Destroy(holder.gameObject);
                return null;
            }
            return holder;
        }

        /// <summary>
        /// Turns a copied cab lever's control into one working <paramref name="port"/> with the given named notches:
        /// its input components and own notch names dropped, its lever stepped, its feeder rekeyed and bound.
        /// False when it has no feeder.
        /// </summary>
        internal static bool RewireNotchedLever(Transform control, string portId, Port port, string[] notches, System.Func<string> hover)
        {
            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => InputComponents.Contains(c.GetType().Name) || c.GetType().Name == "PercentageControlNames")
                         .ToList())
                Object.DestroyImmediate(input);
            var spec = control.GetComponent<DV.CabControls.Spec.Lever>();
            if (spec != null)
            {
                spec.notches = notches.Length;
                spec.useSteppedJoint = true;
                spec.steppedValueUpdate = true;
                // A wheel tick turns a stepped lever by this many notches; the
                // cylinder cock lever's own setting skipped Neutral.
                spec.scrollWheelHoverScroll = 1f;
            }
            control.gameObject.AddComponent<DV.HUD.NotchedControlCustomNames>().customNames = notches;
            var feeder = control.GetComponent<InteractablePortFeeder>();
            if (feeder == null)
                return false;
            feeder.portId = portId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(feeder, port);
            control.gameObject.AddComponent<HoverName>().Source = hover;
            return true;
        }

        /// <summary>
        /// A floor lever's label: a plate flat on the floor aft of its foot,
        /// face up, its text reading from behind, so the handle never hides it.
        /// </summary>
        internal static void PlaceFloorLabel(Transform holder, Transform frame, Transform sourceControl, Transform sourceLabel, TrainCar car, Vector3 floor, string text)
        {
            // A label sits like the S282's blower label to a valve whose wheel
            // faces back along its z, so give it a frame whose z points down,
            // away from someone looking at it, and whose up is forward.
            var up = car.transform.up;
            var forward = car.transform.forward;
            var plate = new GameObject("label frame").transform;
            plate.SetParent(holder, false);
            plate.SetPositionAndRotation(floor + up * LabelAboveFloor - forward * LabelAft,
                Quaternion.LookRotation(-up, forward));
            PlaceLabel(sourceControl, sourceLabel, plate, frame, frame.InverseTransformPoint(plate.position), text, FloorLabelScale);
        }

        // The cab floor under a point: the first upward-facing surface of this
        // car straight below it.
        internal static bool TryFindFloor(TrainCar car, Vector3 from, out Vector3 floor)
        {
            floor = from;
            var down = -car.transform.up;
            // Each collider in its own body's pose, the hits where drawn (CabRay).
            foreach (var hit in CabRay.CastAll(car, from, down, FloorSearch))
            {
                if (Vector3.Dot(hit.Normal, car.transform.up) < 0.7f)
                    continue;
                floor = hit.Point;
                return true;
            }
            return false;
        }

        /// <summary>
        /// A plate under the manifold valve at <paramref name="valveAt"/> (its
        /// center on the manifold's face, in the frame), hung from the valve's
        /// body on a rod behind it.
        /// </summary>
        internal static bool HangLabel(Transform sourceControl, Transform sourceLabel, Transform facing, Transform frame, Vector2 valveAt, string text)
        {
            if (!PlaceLabel(sourceControl, sourceLabel, facing, frame, new Vector3(valveAt.x, valveAt.y - LabelDrop, BodyFront - 0.002f), text))
                return false;
            Pipe(frame, "hanger " + text, new Vector3(valveAt.x, valveAt.y - HangerIntoBody, HangerDepth),
                new Vector3(valveAt.x, valveAt.y - LabelDrop, HangerDepth), HangerRadius);
            return true;
        }

        // A copy of the S282's blower label plate under a wheel, turned as the
        // S282's sits to its valve, smaller, with new text.
        internal static bool PlaceLabel(Transform sourceControl, Transform sourceLabel, Transform control, Transform frame, Vector3 at, string text, float scale = LabelScale)
        {
            if (sourceLabel == null)
                return false;
            var turn = Quaternion.Inverse(sourceControl.rotation) * sourceLabel.rotation;
            var label = Object.Instantiate(sourceLabel.gameObject, frame, false).transform;
            CopiedMaterials.Own(label.gameObject);
            label.name = "label " + text;
            label.SetPositionAndRotation(frame.TransformPoint(at), control.rotation * turn);
            label.localScale = sourceLabel.lossyScale * scale;

            // The stock text is a localization key; ours is plain text.
            foreach (var localize in label.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c.GetType().Name == "Localize").ToList())
                Object.DestroyImmediate(localize);
            var tmp = label.GetComponentInChildren<TextMeshPro>(true);
            if (tmp != null)
                tmp.text = text;
            return tmp != null;
        }

        // The header up the middle, a branch out to each side valve, and a
        // body under every wheel. Plain dark steel; no colliders.
        private static void BuildPipes(Transform frame, bool engine)
        {
            Pipe(frame, "header", new Vector3(0f, HeaderBottom, HeaderDepth), new Vector3(0f, engine ? EngineHeaderTop : HeaderTop, HeaderDepth), HeaderRadius);
            if (engine)
                Pipe(frame, "body STOKER", new Vector3(EngineAt.x, EngineAt.y, HeaderDepth), new Vector3(EngineAt.x, EngineAt.y, BodyFront), BodyRadius);
            foreach (var (at, plate) in Layout)
            {
                if (at.x != 0f)
                    Pipe(frame, "branch " + plate, new Vector3(0f, at.y, HeaderDepth), new Vector3(at.x, at.y, HeaderDepth), BranchRadius);
                Pipe(frame, "body " + plate, new Vector3(at.x, at.y, HeaderDepth), new Vector3(at.x, at.y, BodyFront), BodyRadius);
            }
        }

        // A copy of the loco's own stoker engine valve from its cab prefab, on
        // its own under the manifold, facing as the original does, working the
        // same port; its keys stay with the original. Returns a line for the
        // log.
        private static string PlaceStokerValveCopy(TrainCar car, SimulationFlow flow, Transform frame, Transform liveValve, string sourcePath,
            string portId, Transform sourceControl, Transform sourceLabel, Transform plateFacing, S282ManifoldModel.ValveAnchor seat = null)
        {
            var source = car.carLivery.interiorPrefab != null ? car.carLivery.interiorPrefab.transform.Find(sourcePath) : null;
            if (source == null || !flow.TryGetPort(portId, out var port))
                return $"no '{sourcePath}' working '{portId}' in its cab to copy";
            var holder = Object.Instantiate(source.gameObject, frame, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = "stoker engine valve";
            var feeder = holder.GetComponentsInChildren<InteractablePortFeeder>(true).FirstOrDefault(f => f.portId == portId);
            if (feeder == null)
            {
                Object.DestroyImmediate(holder.gameObject);
                return $"'{sourcePath}' does not work '{portId}'; no copy";
            }
            var control = feeder.transform;
            var at = seat != null ? S282ManifoldModel.V(seat.At) : new Vector3(CopiedValveAt.x, CopiedValveAt.y, WheelDepth);
            holder.rotation = liveValve.rotation;
            holder.position += frame.TransformPoint(at) - control.position;

            foreach (var input in control.GetComponents<MonoBehaviour>().Where(c => InputComponents.Contains(c.GetType().Name)))
                Object.DestroyImmediate(input);
            control.gameObject.AddComponent<SimControlBinder>().Bind(feeder, port);
            control.gameObject.AddComponent<HoverName>().Source = () => StokerHover(car, StokerJetControls.Engine);

            if (seat != null)
            {
                PlaceLabel(sourceControl, sourceLabel, plateFacing, frame, S282ManifoldModel.V(seat.Label), "STOKER");
                return "a second stoker wheel on its own steam line";
            }
            Pipe(frame, "body stoker engine", new Vector3(at.x, at.y, HeaderDepth), new Vector3(at.x, at.y, BodyFront), BodyRadius);
            var supply = BuildSupplyPipe(frame, car, at.y, "stoker engine steam");
            var label = plateFacing != null
                        && HangLabel(sourceControl, sourceLabel, plateFacing, frame, new Vector2(at.x, at.y), "STOKER");
            return $"a copy of its stoker valve under the manifold{(label ? " with a STOKER plate" : "")} ({supply})";
        }

        // The FEF-3's stoker wheel was made from its blower's and kept the
        // blower's keys, so they turned both (tracker #160): it answers the
        // stoker keys of the Hudson, QJ and S484-840 instead.
        private static string RekeyStokerValve(Transform interior, string path)
        {
            var valve = interior.Find(path);
            var control = valve != null ? valve.GetComponentInChildren<InteractablePortFeeder>(true)?.transform : null;
            if (control == null || CabKeys.Unbind(interior, control, "BlowerIncremental", "BlowerAbsolute", "BlowerToggle") == 0)
                return "";
            return "; the blower's keys taken off its stoker valve, which is " + CabKeys.Bind(interior, control, StokerKeys, flip: false);
        }

        private const string StokerKeys = "GearAIncrement";

        // The supply pipe: from the header straight into the panel to the first
        // surface of the loco behind it, with a flange where it enters. The
        // ray runs in the car body's physics pose, where its colliders are; a
        // moving car's transform is interpolated behind it.
        private static string BuildSupplyPipe(Transform frame, TrainCar car, float y, string name = "steam supply") =>
            PipeToBackhead(frame, car, new Vector2(0f, y), HeaderDepth + HeaderRadius * 0.5f, SupplyRadius, FlangeRadius, name, null);

        /// <summary>
        /// A pipe from a point on the manifold's face straight back into the
        /// backhead, with a flange where it enters: to the first surface of the
        /// loco behind it, or, with none, to <paramref name="panelDepth"/> in
        /// the frame. Returns a line for the log.
        /// </summary>
        internal static string PipeToBackhead(Transform frame, TrainCar car, Vector2 at, float fromDepth, float radius, float flangeRadius,
            string name, float? panelDepth, float? plateDepth = null)
        {
            var from = new Vector3(at.x, at.y, fromDepth);
            float end;
            string reached;
            if (plateDepth is float plate)
            {
                end = plate;
                reached = "the manifold's plate";
            }
            else if (CabRay.TryHit(car, frame.TransformPoint(from), frame.forward, SupplySearch, out var distance, out var surface))
            {
                end = fromDepth + distance;
                reached = $"'{surface.name}'";
            }
            else if (panelDepth is float panel && panel > fromDepth)
            {
                end = panel;
                reached = "the panel (no surface found)";
            }
            else
            {
                return $"no backhead within {SupplySearch * 100f:F0} cm behind the manifold for its {name} pipe";
            }
            // Into a plate only to its face's depth: a plate is thin, and the pipe's end behind it would show.
            var into = plateDepth.HasValue && end == plateDepth.Value ? PlateInto : SupplyInto;
            if (end + into > fromDepth)
                Pipe(frame, name, from, new Vector3(at.x, at.y, end + into), radius);
            Pipe(frame, name + " flange", new Vector3(at.x, at.y, end - FlangeThickness), new Vector3(at.x, at.y, end + into), flangeRadius);
            return $"{name} pipe {(end - fromDepth) * 100f:F0} cm back to {reached}";
        }

 internal static float WheelBack(Transform control, Transform frame)
        {
            var back = float.NegativeInfinity;
            foreach (var filter in control.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<Renderer>();
                if (filter.sharedMesh == null || renderer == null || !renderer.enabled)
                    continue;
                var b = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    back = Mathf.Max(back, frame.InverseTransformPoint(filter.transform.TransformPoint(corner)).z);
                }
            }
            return back;
        }

        /// <summary>A valve's body from <paramref name="back"/> out to its wheel's back, or to <paramref name="front"/> if the wheel reaches that far.</summary>
        internal static float BodyFrontTo(Transform control, Transform frame, float front)
        {
            var wheel = WheelBack(control, frame);
            // A little into the wheel's hub, so no light shows between them.
            return float.IsInfinity(wheel) ? front : Mathf.Min(front, wheel + 0.003f);
        }

        internal static Transform Pipe(Transform frame, string name, Vector3 from, Vector3 to, float radius)
        {
            var pipe = new GameObject(name).transform;
            pipe.SetParent(frame, false);
            var along = to - from;
            pipe.localPosition = from;
            pipe.localRotation = Quaternion.LookRotation(along.normalized, Mathf.Abs(along.normalized.y) > 0.9f ? Vector3.forward : Vector3.up);
            pipe.localScale = new Vector3(radius, radius, along.magnitude);
            pipe.gameObject.AddComponent<MeshFilter>().sharedMesh = Cylinder();
            pipe.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Steel();
            return pipe;
        }

        /// <summary>
        /// A pipe in the cab's own iron: the interior atlas's pitted-steel patch on the cab's
        /// material, as the modeled manifold's pipes (Steel where the cab's material is missing).
        /// </summary>
        internal static void CabPipe(Transform frame, string name, Vector3 from, Vector3 to, float radius, Material cab)
        {
            var pipe = Pipe(frame, name, from, to, radius);
            if (cab == null)
                return;
            pipe.GetComponent<MeshFilter>().sharedMesh = IronCylinder();
            pipe.GetComponent<MeshRenderer>().sharedMaterial = cab;
        }

 internal static string PipeToFloor(Transform frame, TrainCar car, Vector2 at, float fromDepth, float backTo, float radius,
            float flangeRadius, string name, Material cab)
        {
            var corner = new Vector3(at.x, at.y, backTo);
            float drop;
            string reached;
            if (TryFindFloor(car, frame.TransformPoint(corner), out var floor) && at.y - frame.InverseTransformPoint(floor).y is float found
                && found > 0f && found <= PumpFloorSearch)
            {
                drop = found;
                reached = "the floor";
            }
            else
            {
                // The S282's cab floor, by the cab's frame.
                drop = at.y - frame.InverseTransformPoint(CabFrame.Of(car).TransformPoint(new Vector3(0f, CabFloorY, 0f))).y;
                reached = "the floor (no surface found)";
                if (drop <= 0f || drop > PumpFloorSearch)
                    return $"no floor within {PumpFloorSearch * 100f:F0} cm below its {name}";
            }
            var foot = new Vector3(at.x, at.y - drop, backTo);
            CabPipe(frame, name, new Vector3(at.x, at.y, fromDepth), corner + new Vector3(0f, 0f, radius), radius, cab);
            CabPipe(frame, name + " down", corner + new Vector3(0f, radius, 0f), foot - new Vector3(0f, SupplyInto, 0f), radius, cab);
            // The elbow, a fitting a size up, and the floor flange.
            CabPipe(frame, name + " elbow", corner + new Vector3(0f, radius * 1.6f, 0f), corner - new Vector3(0f, radius * 1.6f, 0f), radius * 1.3f, cab);
            CabPipe(frame, name + " floor flange", foot + new Vector3(0f, FlangeThickness, 0f), foot - new Vector3(0f, SupplyInto, 0f), flangeRadius, cab);
            return $"{name} pipe {(backTo - fromDepth) * 100f:F0} cm back and {drop * 100f:F0} cm down to {reached}";
        }

        private const float PumpFloorSearch = 1.0f;
        private const float CabFloorY = 1.37f;

        // As Cylinder, its faces on the interior atlas's iron patch (tools/stoker-manifold IRON).
        private static Mesh IronCylinder()
        {
            if (ironCylinder != null)
                return ironCylinder;
            ironCylinder = Object.Instantiate(Cylinder());
            ironCylinder.name = "RealisticFiring iron cylinder";
            var uv = new List<Vector2>();
            foreach (var v in ironCylinder.vertices)
            {
                var around = (Mathf.Atan2(v.y, v.x) / (2f * Mathf.PI)) + 0.5f;
                uv.Add(new Vector2(Mathf.Lerp(0.64f, 0.645f, around), Mathf.Lerp(0.36f, 0.365f, v.z)));
            }
            ironCylinder.SetUVs(0, uv);
            return ironCylinder;
        }

        private static Mesh ironCylinder;

        // A unit cylinder: radius 1, from z = 0 to z = 1, with end caps.
        private static Mesh Cylinder()
        {
            if (cylinder != null)
                return cylinder;
            const int sides = 16;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (var i = 0; i <= sides; i++)
            {
                var angle = 2f * Mathf.PI * i / sides;
                var radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                vertices.Add(radial);
                vertices.Add(radial + Vector3.forward);
                normals.Add(radial);
                normals.Add(radial);
            }
            for (var i = 0; i < sides; i++)
            {
                var a = 2 * i;
                triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
            foreach (var z in new[] { 0f, 1f })
            {
                var center = vertices.Count;
                var normal = z == 0f ? Vector3.back : Vector3.forward;
                vertices.Add(new Vector3(0f, 0f, z));
                normals.Add(normal);
                for (var i = 0; i <= sides; i++)
                {
                    var angle = 2f * Mathf.PI * i / sides;
                    vertices.Add(new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), z));
                    normals.Add(normal);
                }
                for (var i = 0; i < sides; i++)
                {
                    if (z == 0f)
                        triangles.AddRange(new[] { center, center + i + 2, center + i + 1 });
                    else
                        triangles.AddRange(new[] { center, center + i + 1, center + i + 2 });
                }
            }
            cylinder = new Mesh { name = "RealisticFiring cylinder" };
            cylinder.SetVertices(vertices);
            cylinder.SetNormals(normals);
            cylinder.SetTriangles(triangles, 0);
            cylinder.RecalculateBounds();
            return cylinder;
        }

        private static Material Steel()
        {
            if (steel != null)
                return steel;
            steel = new Material(Shader.Find("Standard")) { name = "RealisticFiring steel" };
            steel.color = new Color(0.16f, 0.15f, 0.14f);
            steel.SetFloat("_Metallic", 0.6f);
            steel.SetFloat("_Glossiness", 0.35f);
            return steel;
        }
    }

    /// <summary>
    /// Logs who removes a manifold while its cab is still loaded, to find
    /// what takes it away after a cab reload.
    /// </summary>
    internal sealed class ManifoldTracer : MonoBehaviour
    {
        public TrainCar Car { get; set; }

        /// <summary>Whether it was built for a cab laid out for two (<see cref="S282TwoPersonCab"/>).</summary>
        public bool TwoPerson { get; set; }

        private void OnDestroy()
        {
            if (StokerCab.Rebuilding || Car == null || Car.loadedInterior == null)
                return;
            var ownCab = transform.parent != null && transform.parent.gameObject == Car.loadedInterior;
            Main.Mod.Logger.Log($"{Car.ID}: stoker manifold removed while {(ownCab ? "its" : "another")} cab is loaded; " +
                                StackTraceUtility.ExtractStackTrace().Replace("\n", " | "));
        }
    }

    /// <summary>
    /// Connects a cloned cab control to its sim port once the control's
    /// implementation has spawned, as InteractablePortFeedersController does
    /// for the stock controls it lists.
    /// </summary>
    internal sealed class SimControlBinder : MonoBehaviour
    {
        private InteractablePortFeeder feeder;
        private Port port;
        private bool bound;
        internal bool Bound => bound;

        public void Bind(InteractablePortFeeder portFeeder, Port simPort)
        {
            feeder = portFeeder;
            port = simPort;
        }

        private IEnumerator Start()
        {
            // The stock controller waits two frames for the control to settle.
            yield return null;
            yield return null;
            if (feeder == null || port == null || GetComponent<ControlImplBase>() == null)
            {
                Main.Mod.Logger.Warning($"Cab control '{name}' never spawned; it does not work its port");
                yield break;
            }
            feeder.Init(port, null);
            bound = true;
            yield return null;
            feeder.SetupControlChangedListeners();
        }

        private void OnDestroy()
        {
            if (bound)
                feeder.Deinit();
        }
    }

    /// <summary>Names a cab control under the cursor while it is hovered, where the player's setting has it.</summary>
    internal sealed class HoverName : MonoBehaviour, IHoverReaction
    {
        private bool hovered;

        public string Text { get; set; }

        /// <summary>Text worked out each frame, over <see cref="Text"/>.</summary>
        public System.Func<string> Source { get; set; }

        public void OnHovered() => hovered = true;

        public void OnUnhovered() => hovered = false;

        /// <summary>What a hovered control shows under <paramref name="settings"/>; null with the text off.</summary>
        internal static string Shown(Settings settings, System.Func<string> source, string text) =>
            !settings.ShowValveText ? null : source != null ? source() : text;

        private void Update()
        {
            if (!hovered)
                return;
            var text = Shown(Main.Settings, Source, Text);
            if (string.IsNullOrEmpty(text))
                return;
            var cursorText = SingletonBehaviour<InteractionTextControllerNonVr>.Instance;
            if (cursorText != null)
                cursorText.DisplayText(text);
        }
    }
}
