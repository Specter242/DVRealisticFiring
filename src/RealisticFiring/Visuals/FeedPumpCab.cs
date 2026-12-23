using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DV.CabControls;
using DV.Simulation.Ports;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using TMPro;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The feed pump's cab controls, on the fireman's side as on the
    /// prototypes: its operating valve and gauge beside the stoker manifold
    /// (a Worthington's cold-pump gauge, an Elesco's delivery gauge); on a
    /// hand-fired engine, with no manifold, on the backhead by its injector
    /// lever; or, in a cab with an injector lever each side, the fireman's
    /// lever becomes the pump's valve and the engineer's stays the injector,
    /// as on the NYC.
    /// </summary>
    internal static class FeedPumpCab
    {
        internal readonly struct Spot
        {
            public Spot(Vector2 valve, Vector2 gauge, Vector3? valveInCar = null)
            {
                Valve = valve;
                Gauge = gauge;
                ValveInCar = valveInCar;
            }

            public Vector2 Valve { get; }

            /// <summary>The gauge, in the frame; from the valve when the valve is given in the car's frame.</summary>
            public Vector2 Gauge { get; }

            public Vector3? ValveInCar { get; }
        }

        private static readonly Spot DefaultSpot = new Spot(new Vector2(-0.165f, -0.12f), new Vector2(-0.165f, 0.03f));

        // Seats set this session on the seating bench (SeatingBench, a
        // development tool), by livery, as Spots and LeverGaugeSeats: they
        // come first and are never saved.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, Spot> DevSpots = new Dictionary<string, Spot>();
        internal static readonly Dictionary<string, Vector3> DevLeverGaugeSeats = new Dictionary<string, Vector3>();
#endif

        /// <summary>Where the pump's valve and gauge go beside the manifold for <paramref name="livery"/>: the bench's seat, the profile's, or the default.</summary>
        internal static Spot SpotFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.FeedPumpSpot is Spot seated ? seated
            : MakerFitRegistry.TryGetFeedPumpSpot(livery, out var maker) ? maker
#else
            DevSpots.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.FeedPumpSpot is Spot seated ? seated
            : MakerFitRegistry.TryGetFeedPumpSpot(livery, out var maker) ? maker
#endif
            : DefaultSpot;

        /// <summary>Where an oil burner's wall gauge goes from its handwheel for <paramref name="livery"/>: the bench's seat, the profile's, or the default.</summary>
        internal static Vector3 LeverGaugeSeatFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.FeedPumpLeverGaugeSeat is Vector3 seated ? seated
            : MakerFitRegistry.TryGetFeedPumpWallGauge(livery, out var maker) ? maker
#else
            DevLeverGaugeSeats.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.FeedPumpLeverGaugeSeat is Vector3 seated ? seated
            : MakerFitRegistry.TryGetFeedPumpWallGauge(livery, out var maker) ? maker
#endif
            : LeverGaugeDefault;

        // Whether a livery's wall gauge is seated (by the bench, profile, or maker fit).
#if PUBLIC_RELEASE
        private static bool LeverGaugeSeated(string livery) => LocomotiveProfiles.For(livery)?.Cab.FeedPumpLeverGaugeSeat.HasValue == true || MakerFitRegistry.TryGetFeedPumpWallGauge(livery, out _);
#else
        private static bool LeverGaugeSeated(string livery) => DevLeverGaugeSeats.ContainsKey(livery) || LocomotiveProfiles.For(livery)?.Cab.FeedPumpLeverGaugeSeat.HasValue == true || MakerFitRegistry.TryGetFeedPumpWallGauge(livery, out _);
#endif

        // A hand-fired engine with a feed pump has no stoker manifold to carry
        // its valve and gauge: they stand on the backhead in a frame of their
        // own (x right, y up, z into the backhead), the valve where its spot
        // gives it in the car's frame, or, unseated, this far from the cab's
        // injector lever toward the cab's middle and down, m, the gauge above
        // it. Where each was built, for the seating bench to start from.
        internal const string BackheadRoot = "[RealisticFiring feed pump]";
        private static readonly Vector2 BackheadFromLever = new Vector2(0.25f, -0.15f);
        private static readonly Vector2 BackheadGauge = new Vector2(0f, 0.12f);
        private static readonly Dictionary<string, Spot> BuiltOnBackhead = new Dictionary<string, Spot>();
        private static readonly ConditionalWeakTable<TrainCar, BackheadLog> BackheadLogs =
            new ConditionalWeakTable<TrainCar, BackheadLog>();

        private sealed class BackheadLog
        {
            public string Note;
            public int InteriorId;
            public bool Built;
        }

        // A spot that gives the valve in the car's frame, from the bench or the profile.
        private static Spot? SeatedInCar(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.FeedPumpSpot is Spot seated && seated.ValveInCar.HasValue ? seated
            : MakerFitRegistry.TryGetFeedPumpSpot(livery, out var maker) && maker.ValveInCar.HasValue ? maker
#else
            DevSpots.TryGetValue(livery, out var dev) && dev.ValveInCar.HasValue ? dev
            : LocomotiveProfiles.For(livery)?.Cab.FeedPumpSpot is Spot seated && seated.ValveInCar.HasValue ? seated
            : MakerFitRegistry.TryGetFeedPumpSpot(livery, out var maker) && maker.ValveInCar.HasValue ? maker
#endif
            : (Spot?)null;

        // Marks a pump built on the seat box beside the manifold, not on the backhead.
        private const string SeatBoxMark = "on the seat box";
        // Marks one there piped from the floor, no manifold panel behind it.
        private const string FloorMark = "piped from the floor";

        // As SeatedInCar(livery), but a cab laid out for two takes its own seat after the bench's.
        private static Spot? SeatedInCar(TrainCar car, Transform interior) =>
#if !PUBLIC_RELEASE
            DevSpots.TryGetValue(car.carLivery.id, out var dev) && dev.ValveInCar.HasValue ? dev :
#endif
            SeatBoxSpot(car, interior) ?? SeatedInCar(car.carLivery.id);

        private static Spot? SeatBoxSpot(TrainCar car, Transform interior) =>
            S282TwoPersonCab.Applies(car) && LocomotiveProfiles.For(car.carLivery.id)?.Cab.FeedPumpSpotTwoPerson is Spot two
                ? two : (Spot?)null;

        // Whether the modeled manifold's panel closes the seat box's front in this cab. Without it (an oil
        // burner, no stoker, or no model) the open front has nothing to carry the pump's pipes, so they run
        // down into the cab floor instead.
        private static bool SeatBoxPanelBuilt(Transform interior)
        {
            var manifold = interior != null ? interior.Find(StokerCab.RootName) : null;
            return manifold != null && manifold.GetComponent<ManifoldTracer>() is ManifoldTracer built && built.TwoPerson
                && manifold.Find("model") != null;
        }

        // The manifold's plate's front face along the pump frame's z, where its pipes end; null without the plate.
        private static float? SeatBoxPlateDepth(Transform interior, Transform frame)
        {
            var manifold = interior != null ? interior.Find(StokerCab.RootName) : null;
            if (manifold == null || !S282ManifoldModel.TryLoad(out var model) || !(model.PlateFront is float front))
                return null;
            return frame.InverseTransformPoint(manifold.TransformPoint(new Vector3(0f, 0f, front))).z;
        }

        // Whether the built pump stands where it should now: the cab's layout changed moves it.
        private static bool InPlace(TrainCar car, Transform interior, Transform root)
        {
#if !PUBLIC_RELEASE
            if (DevSpots.ContainsKey(car.carLivery.id))
                return true;
#endif
            var onSeatBox = SeatBoxSpot(car, interior).HasValue;
            // The manifold's panel can be built after the pump (or taken out): its pipes then go to the panel.
            return (root.Find(SeatBoxMark) != null) == onSeatBox
                && (!onSeatBox || (root.Find(FloorMark) != null) == !SeatBoxPanelBuilt(interior));
        }

        /// <summary>Rebuilds the pump's valve and gauge in <paramref name="car"/>'s cab where they are already built, as the cab's layout changes.</summary>
        public static void Rebuild(TrainCar car, Transform interior)
        {
            var old = interior != null ? interior.Find(BackheadRoot) : null;
            if (old == null)
                return;
            Object.DestroyImmediate(old.gameObject);
            var result = AttachOnBackhead(car, interior, moved: true);
            if (result != null)
                Main.Mod.Logger.Log($"{car.LogName()}: {result}");
        }

        /// <summary>Where a backhead pump valve and gauge stand for <paramref name="livery"/>: seated, or as last built.</summary>
        internal static Spot BackheadSpotFor(string livery) =>
            SeatedInCar(livery) ?? (BuiltOnBackhead.TryGetValue(livery, out var built) ? built : new Spot(Vector2.zero, BackheadGauge, Vector3.zero));

        /// <summary>
        /// Fits the pump in this cab and reports the result when it changes.
        /// The same car can load many copies of its cab.
        /// </summary>
        public static string AttachOnBackhead(TrainCar car, Transform interior, bool moved = false)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            var note = BuildOnBackhead(car, interior);
            if (note == null)
                return null;
            var log = BackheadLogs.GetOrCreateValue(car);
            var interiorId = interior.GetInstanceID();
            var built = interior.Find(BackheadRoot) != null;
            var lostInSameCab = built && log.Built && log.InteriorId == interiorId;
            if (!lostInSameCab && log.Note == note)
            {
                log.InteriorId = interiorId;
                log.Built = built;
                return null;
            }
            log.Note = note;
            log.InteriorId = interiorId;
            log.Built = built;
            // Rebuilt on purpose (the cab's layout or the manifold changed), or found missing from a cab it was built in.
            return moved ? "the feed pump's valve and gauge moved with the cab's layout: " + note
                : lostInSameCab ? "the feed pump's valve and gauge were missing from the cab and are built again; " + note : note;
        }

        // A hand-fired cab with no stoker manifold carries the pump's valve
        // and gauge on the backhead by its injector lever.
        private static string BuildOnBackhead(TrainCar car, Transform interior)
        {
            if (car == null || interior == null || interior.Find(BackheadRoot) != null || !InjectorRig.TryGet(car, out var rig)
                || !FeedwaterFit.TryGet(car.carLivery.id, out var fit) || fit.OnInjectorLever)
                return null;
            if (fit.Upgrade)
                CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);
            if (rig.Pump == null)
                return null;
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            // On a stoker engine the manifold carries it, but for an upgrade's, which has a seat of its own.
            if (flow == null || !fit.Upgrade && flow.OrderedSimComps.Any(c => c != null && c.id == StokerJetControls.Master.Id))
                return null;
            float Across(Component c) => car.transform.InverseTransformPoint(c.transform.position).x;
            var lever = interior.GetComponentsInChildren<InteractablePortFeeder>(true)
                .Where(f => f.portId == rig.LeverPortId)
                .OrderBy(Across)
                .FirstOrDefault();
            var seated = SeatedInCar(car, interior);
            var onSeatBox = seated.HasValue && SeatBoxSpot(car, interior) is Spot box && box.Equals(seated.Value);
            if (lever == null && !seated.HasValue)
                return "no injector lever in the cab to place the feed pump's valve by";
            if (!DV.Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var source) || source.interiorPrefab == null)
                return $"no {StokerCab.SourceLivery} cab to take the feed pump's valve from";
            var sourceValve = source.interiorPrefab.transform.Find(StokerCab.SourceValve);
            var sourceControl = sourceValve != null ? sourceValve.Find(StokerCab.SourceControl) : null;
            if (sourceControl == null)
                return $"no '{StokerCab.SourceValve}/{StokerCab.SourceControl}' in the {StokerCab.SourceLivery} cab for the feed pump's valve";
            var sourceLabel = source.interiorPrefab.transform.Find(StokerCab.SourceLabel);

            var id = car.carLivery.id;
            var spot = seated ?? FromLever(car, lever.transform);
            BuiltOnBackhead[id] = spot;
            var root = new GameObject(BackheadRoot);
            root.SetActive(false);
            root.transform.SetParent(interior, false);
            var frame = new GameObject("frame").transform;
            frame.SetParent(root.transform, false);
            var cab = CabFrame.Of(car);
            var toFloor = onSeatBox && !SeatBoxPanelBuilt(interior);

#if !PUBLIC_RELEASE
            var devPumpOverride = DevSpots.ContainsKey(id);
#else
            const bool devPumpOverride = false;
#endif
            var fittings = LocomotiveProfiles.For(id)?.Cab.Fittings;
            var pumpModel = onSeatBox ? (toFloor ? fittings?.FeedPumpTwoPersonFloor : fittings?.FeedPumpTwoPerson) : fittings?.FeedPump;
            string fittingKey = null;
            var useDonorMaterial = false;
            S282CabFittingsModel.Fitting fitting = null;
            if (pumpModel is ModeledFitting pm && (!pm.HonorDevOverride || !devPumpOverride))
            {
                fittingKey = pm.Key;
                useDonorMaterial = pm.UseDonorMaterial;
                if (pm.Source == FittingModelSource.S282)
                    S282CabFittingsModel.TryGet(fittingKey, out fitting);
                else if (pm.Source == FittingModelSource.SantaFeBr95)
                    fitting = SantaFeBr95Fittings.Get(fittingKey);
            }
            if (fitting?.Wheel != null && fitting.Gauge != null
                && flow.TryGetPort(FeedwaterFit.Valve.PortId, out var pumpPort))
            {
                frame.SetPositionAndRotation(cab.TransformPoint(fitting.Origin), cab.rotation * fitting.Turn);
                fitting.AttachMeshes(root, frame, useDonorMaterial ? source.interiorPrefab.transform : interior, fittingKey);

                var wheelSeat = new GameObject("wheel seat").transform;
                wheelSeat.SetParent(frame, false);
                wheelSeat.localPosition = S282ManifoldModel.V(fitting.Wheel.At);
                wheelSeat.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(fitting.Wheel.Axis));
                var control = StokerCab.PlaceWheel(sourceValve, wheelSeat, Vector3.zero, FeedwaterFit.Valve, pumpPort, fitting.Wheel.Scale);
                control.GetComponent<HoverName>().Source = () => Hover(rig);

                if (sourceLabel != null && fitting.Plate != null)
                {
                    var plateFrame = new GameObject("plate seat").transform;
                    plateFrame.SetParent(frame, false);
                    plateFrame.localPosition = S282ManifoldModel.V(fitting.Plate.At);
                    plateFrame.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(fitting.Plate.Facing));
                    StokerCab.PlaceLabel(sourceControl, sourceLabel, plateFrame, frame, plateFrame.localPosition,
                        string.IsNullOrEmpty(fitting.Plate.Text) ? "FEED PUMP" : fitting.Plate.Text, fitting.Plate.Scale);
                }

                var open = fit.Type == FeedHeaterType.Open;
                var gauge = StokerGauges.BuildOne(frame, source.interiorPrefab.transform, S282ManifoldModel.V(fitting.Gauge.At),
                    open ? PressureDial.FeedPump : PressureDial.Feedwater, () => rig.PumpFlow.Gauge);
                FeedPumpSounds.Attach(car, rig, fit.Type, frame);

                if (onSeatBox)
                    new GameObject(SeatBoxMark).transform.SetParent(root.transform, false);
                if (toFloor)
                    new GameObject(FloorMark).transform.SetParent(root.transform, false);
                root.SetActive(true);
                gauge.WriteScales();
                var orig = fitting.Origin;
                return $"{rig.PumpName} feed pump (modeled stand '{fittingKey}') at ({orig.x:F2}, {orig.y:F2}, {orig.z:F2}) m in the car frame";
            }

            frame.SetPositionAndRotation(cab.TransformPoint(spot.ValveInCar.Value), Quaternion.LookRotation(cab.forward, cab.up));
            var plateDepth = onSeatBox && !toFloor ? SeatBoxPlateDepth(interior, frame) : null;
            var cabMaterial = toFloor ? interior.Find(S282OilCab.InteriorMaterialPath)?.GetComponent<MeshRenderer>()?.sharedMaterial : null;
            var built = BuildInManifold(car, flow, frame, source.interiorPrefab.transform, sourceValve, sourceControl, sourceLabel, null, spot,
                toFloor ? "on the seat box, piped up from the floor"
                : onSeatBox ? "on the seat box beside the stoker manifold" : lever != null ? $"by the injector lever '{lever.name}'" : "on the backhead",
                toFloor, cabMaterial, plateDepth);
            if (onSeatBox)
                new GameObject(SeatBoxMark).transform.SetParent(root.transform, false);
            if (toFloor)
                new GameObject(FloorMark).transform.SetParent(root.transform, false);
            root.SetActive(true);
            built.Gauge?.WriteScales();
            var at = spot.ValveInCar.Value;
            return built.Note == null ? null
                : built.Note + $", the valve at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m in the car frame" + (seated.HasValue ? " (seated for the livery)" : "");
        }

        // The unseated spot: off the lever toward the cab's middle and down, the gauge above.
        private static Spot FromLever(TrainCar car, Transform lever)
        {
            var at = car.transform.InverseTransformPoint(lever.position);
            var inward = at.x < 0f ? 1f : -1f;
            return new Spot(Vector2.zero, BackheadGauge, new Vector3(at.x + inward * BackheadFromLever.x, at.y + BackheadFromLever.y, at.z));
        }

        private static readonly Dictionary<TrainCar, string> CheckedGuids = new Dictionary<TrainCar, string>();
        private static float nextCheck;
        private static int fittedVersion = -1;

        internal static void TrackUpgradeCar(TrainCar car) => CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);

        internal static void Untrack(TrainCar car) => CheckedGuids.Remove(car);

        internal static bool AnyGuidChanged()
        {
            foreach (var pair in CheckedGuids)
            {
                var car = pair.Key;
                if (car == null || car.loadedInterior == null)
                    return true;
                if (!System.String.Equals(pair.Value, Upgrades.Fittings.CarGuidOf(car), System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds an upgrade's pump valve and gauge in a loaded cab once it is
        /// bought, and takes them out if the menu's rule unfits it, checking
        /// once a second; call every frame.
        /// </summary>
        public static void EnsureFitted()
        {
            var refit = fittedVersion != Upgrades.Fittings.Version || AnyGuidChanged();
            if (!refit && !CabPreload.FreshCab && Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + 1f;
            fittedVersion = Upgrades.Fittings.Version;
            foreach (var key in CheckedGuids.Keys.ToList())
                if (key == null || key.loadedInterior == null)
                    CheckedGuids.Remove(key);
            foreach (var rig in InjectorRig.All)
            {
                var car = rig.Car;
                if (car == null)
                    continue;
                if (rig.Pump == null)
                    BackheadLogs.Remove(car);
                var interior = car.loadedInterior != null ? car.loadedInterior.transform : null;
                if (interior == null || !FeedwaterFit.TryGet(car.carLivery.id, out var fit) || !fit.Upgrade)
                    continue;
                CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);
                var root = interior.Find(BackheadRoot);
                if (root != null && rig.Pump == null)
                {
                    Object.DestroyImmediate(root.gameObject);
                    Main.Mod.Logger.Log($"{car.ID}: the feed pump is no longer fitted; its valve and gauge are taken out of the cab");
                    continue;
                }
                if (root != null && rig.Pump != null && !InPlace(car, interior, root))
                {
                    Rebuild(car, interior);
                    continue;
                }
                if (root != null || rig.Pump == null)
                    continue;
                var result = AttachOnBackhead(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log($"{car.ID}: {result}");
            }
        }

        /// <summary>Rebuilds every loaded backhead pump valve and gauge, as the seating bench moves them.</summary>
        public static void RebuildOnBackhead()
        {
            foreach (var rig in InjectorRig.All)
            {
                var car = rig.Car;
                var interior = car != null && car.loadedInterior != null ? car.loadedInterior.transform : null;
                var old = interior != null ? interior.Find(BackheadRoot) : null;
                if (old == null)
                    continue;
                Object.DestroyImmediate(old.gameObject);
                var result = BuildOnBackhead(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log($"{car.LogName()}: {result}");
            }
        }

        /// <summary>Moves every loaded lever-mounted pump gauge, as the seating bench moves it.</summary>
        public static void RebuildLeverGauges()
        {
            foreach (var rig in InjectorRig.All)
            {
                var car = rig.Car;
                var interior = car != null && car.loadedInterior != null ? car.loadedInterior.transform : null;
                var old = interior != null ? interior.Find(LeverGaugeRoot) : null;
                if (old == null || rig.Pump == null || !FeedwaterFit.TryGet(car.carLivery.id, out var fit))
                    continue;
                Object.DestroyImmediate(old.gameObject);
                var lever = interior.GetComponentsInChildren<InteractablePortFeeder>(true).FirstOrDefault(f => f.portId == FeedwaterFit.Valve.PortId);
                if (lever == null)
                    continue;
                var result = BuildLeverGauge(car, interior, rig, fit, lever.transform);
                if (result != null)
                    Main.Mod.Logger.Log($"{car.LogName()}: feed pump {result}");
            }
        }

        private const float GaugeDepth = 0.035f;
        private const float WheelDepth = -0.012f;
        private const float BodyBack = 0.035f;
        private const float BodyFront = -0.004f;
        private const float BodyRadius = 0.014f;
        private const float FlangeRadius = 0.03f;
        private const float GaugeLineRadius = 0.006f;
        private const float GaugeLineFlange = 0.013f;

        // Where a pipe ends with no surface found behind it, in the frame, m.
        private const float FallbackPanelDepth = 0.15f;
        // Piped from the floor (the open seat box's front): where each run turns down, the gauge line's
        // behind the valve's so the two pass clear of each other.
        private const float ValveRunBack = 0.075f;
        private const float GaugeRunBack = 0.11f;

        // The cab label beside a lever is within this of it, m.
        private const float LabelReach = 0.45f;

        // A loco with no stoker manifold (an oil burner) carries the pump's
        // gauge on the cab's side wall by the fireman's handwheel that works
        // the pump: along the wall (toward the front), up from the handwheel,
        // and its back out from the wall's collider, m, unless seated. The
        // collider can lie outside the drawn wall (the 2901's does, by a few
        // cm), so the back stands off it.
        internal const string LeverGaugeRoot = "[RealisticFiring feed pump gauge]";
        private static readonly Vector3 LeverGaugeDefault = new Vector3(0f, 0.25f, 0.06f);
        private const float WallSearch = 1.5f;

        /// <summary>
        /// Builds the pump's valve (unless the fireman's injector lever works
        /// it) and gauge in the manifold's frame, or <paramref name="at"/> in
        /// a frame of their own, which must still be inactive. Returns a line
        /// for the log and the gauge to write once the frame is active, or
        /// nulls.
        /// </summary>
        public static (string Note, StokerGauges.Built Gauge) BuildInManifold(TrainCar car, SimulationFlow flow, Transform frame, Transform cabPrefab,
            Transform sourceValve, Transform sourceControl, Transform sourceLabel, Transform plateFacing, Spot? at = null,
            string where = "beside the manifold", bool toFloor = false, Material cabMaterial = null, float? plateDepth = null,
            S282ManifoldModel manifold = null)
        {
            if (car == null || flow == null || !InjectorRig.TryGet(car, out var rig) || rig.Pump == null
                || !FeedwaterFit.TryGet(car.carLivery.id, out var fit) || !flow.TryGetPort(FeedwaterFit.Valve.PortId, out var port))
                return (null, null);
            // An upgrade's pump stands on the backhead in its own seat, stoker or not.
            if (fit.Upgrade && at == null)
                return (null, null);

            if (manifold != null && manifold.IsNorthern)
            {
                // The Worthington's steam line, plate tab and cold-pump gauge bracket are part of both LODs.
                var valve = manifold.FeedValve;
                var wheel = StokerCab.PlaceWheel(sourceValve, frame, S282ManifoldModel.V(valve.At),
                    FeedwaterFit.Valve, port, valve.WheelScale ?? 1f, gripOnly: true);
                wheel.GetComponent<HoverName>().Source = () => Hover(rig);
                StokerCab.PlaceLabel(sourceControl, sourceLabel, frame, frame, S282ManifoldModel.V(valve.Label), "FEED PUMP");
                var coldPump = StokerGauges.BuildOne(frame, cabPrefab, S282ManifoldModel.V(manifold.FeedGauge.At),
                    PressureDial.FeedPump, GaugeReader(rig, true));
                FeedPumpSounds.Attach(car, rig, fit.Type, frame);
                return ($"{rig.PumpName} valve and cold-pump gauge on the backhead", coldPump);
            }
            var spot = at ?? SpotFor(car.carLivery.id);
            var valveAt = spot.Valve;
            var gaugeAt = spot.Gauge;
            var gaugeDepth = GaugeDepth;
            if (fit.OnInjectorLever && spot.ValveInCar is Vector3 handwheel)
            {
                // The native wheel faces straight back even when the stoker manifold is tilted.
                // Keep the gauge under the manifold root for cleanup, in the wheel's own plane.
                var cab = CabFrame.Of(car);
                var mount = new GameObject("feedwater gauge mount").transform;
                mount.SetParent(frame, false);
                mount.SetPositionAndRotation(cab.TransformPoint(handwheel), cab.rotation);
                frame = mount;
                gaugeDepth = 0f;
                where = "beside the feed pump handwheel";
            }
            else if (spot.ValveInCar is Vector3 inCar)
            {
                var local = frame.InverseTransformPoint(CabFrame.Of(car).TransformPoint(inCar));
                valveAt = new Vector2(local.x, local.y);
                gaugeAt = valveAt + spot.Gauge;
            }
            var valvePoint = new Vector3(valveAt.x, valveAt.y, WheelDepth);
            var gaugePoint = new Vector3(gaugeAt.x, gaugeAt.y, gaugeDepth);

            var notes = new List<string>();
            if (!fit.OnInjectorLever && sourceValve != null)
            {
                // The valve's body runs back into the boiler.
                var control = StokerCab.PlaceWheel(sourceValve, frame, valvePoint, FeedwaterFit.Valve, port);
                // Against a plate the body ends in it, not behind it.
                var bodyBack = plateDepth is float plate ? Mathf.Min(BodyBack, plate + 0.003f) : BodyBack;
                StokerCab.Pipe(frame, "body feed pump", new Vector3(valvePoint.x, valvePoint.y, bodyBack),
                    new Vector3(valvePoint.x, valvePoint.y, StokerCab.BodyFrontTo(control, frame, BodyFront)), BodyRadius);
                notes.Add(toFloor
                    ? StokerCab.PipeToFloor(frame, car, new Vector2(valvePoint.x, valvePoint.y), BodyBack, ValveRunBack, BodyRadius, FlangeRadius,
                        "feed pump valve", cabMaterial)
                    : StokerCab.PipeToBackhead(frame, car, new Vector2(valvePoint.x, valvePoint.y), bodyBack, BodyRadius, FlangeRadius,
                        "feed pump valve", FallbackPanelDepth, plateDepth));
                control.GetComponent<HoverName>().Source = () => Hover(rig);
                // Turned as the manifold's plates are, or, alone, as its own wheel.
                var labelled = StokerCab.HangLabel(sourceControl, sourceLabel, plateFacing != null ? plateFacing : control, frame,
                    new Vector2(valvePoint.x, valvePoint.y), "FEED PUMP");
                notes.Add("its operating valve" + (labelled ? " and plate" : ""));
            }
            var open = fit.Type == FeedHeaterType.Open;
            var gauge = StokerGauges.BuildOne(frame, cabPrefab, gaugePoint, open ? PressureDial.FeedPump : PressureDial.Feedwater, GaugeReader(rig, open));
            notes.Add(open ? "a cold-pump gauge" : "a delivery gauge");
            if (manifold?.FeedBracket != null && gauge.Count > 0)
            {
                // Share the dial's seat and orientation, independently of the tilted stoker header.
                var bracket = new GameObject("feedwater gauge bracket").transform;
                bracket.SetParent(frame, false);
                bracket.localPosition = gaugePoint;
                StokerCab.AttachLods(bracket, cabMaterial,
                    manifold.Mesh(manifold.FeedBracket.First(m => m.Lod == 0)),
                    manifold.Mesh(manifold.FeedBracket.First(m => m.Lod == 1)));
                notes.Add("bolted bracket");
            }
            // Its gauge line, from behind the gauge into the boiler.
            notes.Add(toFloor
                ? StokerCab.PipeToFloor(frame, car, new Vector2(gaugePoint.x, gaugePoint.y), gaugePoint.z - 0.005f, GaugeRunBack, GaugeLineRadius,
                    GaugeLineFlange, "gauge line", cabMaterial)
                : StokerCab.PipeToBackhead(frame, car, new Vector2(gaugePoint.x, gaugePoint.y), gaugePoint.z - 0.005f, GaugeLineRadius,
                    GaugeLineFlange, "gauge line", FallbackPanelDepth, plateDepth));
            FeedPumpSounds.Attach(car, rig, fit.Type, frame);
            return ($"{rig.PumpName} feed pump: " + string.Join(", ", notes) + " " + where, gauge);
        }

        /// <summary>
        /// In a cab with an injector lever each side, makes the fireman's (the
        /// left) the pump's operating valve, keys removed and plate relabeled.
        /// Returns a line for the log, or null.
        /// </summary>
        public static string RebindInjectorLever(TrainCar car, Transform interior)
        {
            if (car == null || interior == null || !InjectorRig.TryGet(car, out var rig) || rig.Pump == null
                || !FeedwaterFit.TryGet(car.carLivery.id, out var fit) || !fit.OnInjectorLever)
                return null;
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            if (flow == null || !flow.TryGetPort(FeedwaterFit.Valve.PortId, out var port))
                return null;
            float Across(Component c) => car.transform.InverseTransformPoint(c.transform.position).x;
            var levers = interior.GetComponentsInChildren<InteractablePortFeeder>(true)
                .Where(f => f.portId == rig.LeverPortId)
                .OrderBy(Across)
                .ToList();
            if (levers.Count < 2 || Across(levers[0]) >= 0f)
                return "no fireman's injector lever to work the feed pump";

            var feeder = levers[0];
            feeder.portId = FeedwaterFit.Valve.PortId;
            foreach (var input in feeder.GetComponents<MonoBehaviour>().Where(c => StokerCab.InputComponents.Contains(c.GetType().Name)).ToList())
                Object.DestroyImmediate(input);
            feeder.gameObject.AddComponent<FeederRebinder>().Bind(feeder, port);
            feeder.gameObject.AddComponent<HoverName>().Source = () => Hover(rig);
            var relabeled = Relabel(interior, feeder.transform, "FEED PUMP");
            var gauge = OilBurnerFit.IsOilBurner(car) ? BuildLeverGauge(car, interior, rig, fit, feeder.transform) : null;
            return $"the fireman's injector lever '{feeder.name}' works the {rig.PumpName} feed pump" + (relabeled ? ", its plate relabeled" : "") +
                   (gauge != null ? $", {gauge}" : "");
        }

        // The pump's gauge, its line to the backhead, and the pump's sounds,
        // above the handwheel that works it. Returns a note for the log, or null.
        private static string BuildLeverGauge(TrainCar car, Transform interior, InjectorRig rig, FeedwaterFit.Fit fit, Transform lever)
        {
            if (!DV.Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var livery) || livery.interiorPrefab == null)
                return null;
            // A collider on the 2901 sits outside the planking. Seat the whole bracket on
            // the measured inner face and keep the original free placement for bench moves.
            var wallModel = LocomotiveProfiles.For(car)?.Cab.Fittings?.FeedPumpLeverGauge;
            if (wallModel is ModeledFitting wm && wm.Source == FittingModelSource.SantaFeBr95
#if !PUBLIC_RELEASE
                && (!wm.HonorDevOverride || !DevLeverGaugeSeats.ContainsKey(car.carLivery.id))
#endif
                && SantaFeBr95Fittings.Get(wm.Key) is S282CabFittingsModel.Fitting stand && stand.Gauge != null)
            {
                var assembly = new GameObject(LeverGaugeRoot);
                assembly.SetActive(false);
                assembly.transform.SetParent(interior, false);
                var donor = livery.interiorPrefab.transform;
                var bracket = SantaFeBr95Fittings.Mount(car, assembly.transform, wm.Key, stand, donor);
                var cold = StokerGauges.BuildOne(bracket, donor, S282ManifoldModel.V(stand.Gauge.At),
                    PressureDial.FeedPump, GaugeReader(rig, true));
                FeedPumpSounds.Attach(car, rig, fit.Type, bracket);
                assembly.SetActive(true);
                cold.WriteScales();
                return "its cold-pump gauge on the fireman's wall bracket";
            }
            var seated = LeverGaugeSeated(car.carLivery.id);
            var spot = LeverGaugeSeatFor(car.carLivery.id);
            var up = car.transform.up;
            var at = lever.position + car.transform.forward * spot.x + up * spot.y;
            // Out to the wall on the handwheel's side of the cab.
            var outward = car.transform.InverseTransformPoint(lever.position).x < 0f ? -car.transform.right : car.transform.right;
            var onWall = TryFindWall(car, at, outward, out var wall, out var normal);

            var root = new GameObject(LeverGaugeRoot);
            root.SetActive(false);
            root.transform.SetParent(interior, false);
            var frame = new GameObject("frame").transform;
            frame.SetParent(root.transform, false);
            // z into the wall (or the backhead without one), y up; the dial faces -z.
            frame.SetPositionAndRotation(onWall ? wall : at, Quaternion.LookRotation(onWall ? -normal : car.transform.forward, up));
            var open = fit.Type == FeedHeaterType.Open;
            var gauge = StokerGauges.BuildOne(frame, livery.interiorPrefab.transform, Vector3.zero,
                open ? PressureDial.FeedPump : PressureDial.Feedwater, GaugeReader(rig, open));
            var dial = frame.childCount > 0 ? frame.GetChild(frame.childCount - 1) : null;
            if (dial != null && onWall)
            {
                // Its back the standoff out from the wall's collider.
                var back = Back(frame, dial);
                dial.localPosition += new Vector3(0f, 0f, -spot.z - back);
            }
            FeedPumpSounds.Attach(car, rig, fit.Type, frame);
            root.SetActive(true);
            gauge.WriteScales();
            var local = car.transform.InverseTransformPoint(frame.position);
            return $"its {(open ? "cold-pump" : "delivery")} gauge " + (onWall ? "on the cab wall" : "facing the backhead (no wall found)") +
                   $" at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m in the car frame" + (seated ? " (seated for the livery)" : "");
        }

        // Open-heater (Worthington SA) cold-pump gauges kick with each stroke of the reciprocating
        // hot-water pump; closed centrifugal (Elesco) delivery gauges read steady.
        private static System.Func<float> GaugeReader(InjectorRig rig, bool open)
        {
            if (!open)
                return () => rig.PumpFlow.Gauge;
            var pulse = new FeedPumpGaugePulse();
            return () =>
            {
                var flow = rig.PumpFlow;
                return pulse.Sample(Time.deltaTime, flow.Gauge, flow.Speed, flow.State);
            };
        }

        // The cab's side wall out from a point: the first surface of the loco
        // facing back in.
        private static bool TryFindWall(TrainCar car, Vector3 from, Vector3 outward, out Vector3 point, out Vector3 normal)
        {
            point = from;
            normal = -outward;
            // Each collider in its own body's pose, the hits where drawn (CabRay).
            foreach (var hit in CabRay.CastAll(car, from, outward, WallSearch))
            {
                if (Vector3.Dot(hit.Normal, -outward) < 0.7f)
                    continue;
                point = hit.Point;
                normal = hit.Normal;
                return true;
            }
            return false;
        }

        // How far the gauge's meshes reach along the frame's z (into the wall).
        private static float Back(Transform frame, Transform gauge)
        {
            var back = float.MinValue;
            foreach (var filter in gauge.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                    continue;
                var bounds = filter.sharedMesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                        (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                    back = Mathf.Max(back, frame.InverseTransformPoint(filter.transform.TransformPoint(corner)).z);
                }
            }
            return back > float.MinValue ? back : 0f;
        }

        // The cab plate nearest a lever, named for the injector, gets new text.
        private static bool Relabel(Transform interior, Transform lever, string text)
        {
            var plate = InjectorPlate(interior, lever);
            if (plate == null)
                return false;
            Retext(plate, text);
            return true;
        }

        /// <summary>The cab's injector plate nearest <paramref name="lever"/>, or null.</summary>
        internal static TextMeshPro InjectorPlate(Transform interior, Transform lever) =>
            interior.GetComponentsInChildren<TextMeshPro>(true)
                .Where(t => Path(t.transform).ToLowerInvariant().Contains("injector"))
                .Select(t => (Text: t, Distance: Vector3.Distance(t.transform.position, lever.position)))
                .Where(t => t.Distance < LabelReach)
                .OrderBy(t => t.Distance)
                .Select(t => t.Text)
                .FirstOrDefault();

        /// <summary>Gives a plate plain text in place of its localization key.</summary>
        internal static void Retext(TextMeshPro plate, string text)
        {
            if (plate == null)
                return;
            foreach (var localize in plate.GetComponentsInParent<MonoBehaviour>(true)
                         .Concat(plate.GetComponentsInChildren<MonoBehaviour>(true))
                         .Where(c => c.GetType().Name == "Localize" || c.GetType().Name == "LabelLocalizer")
                         .ToList())
                Object.DestroyImmediate(localize);
            // Shrunk to fit its plate if longer than the stock word ("INJ STEA").
            if (!plate.enableAutoSizing)
            {
                plate.fontSizeMax = plate.fontSize;
                plate.fontSizeMin = plate.fontSize * 0.5f;
                plate.enableAutoSizing = true;
            }
            plate.textWrappingMode = TextWrappingModes.NoWrap;
            plate.text = text;
        }

        private static string Path(Transform t)
        {
            var names = new List<string>();
            for (; t != null; t = t.parent)
                names.Add(t.name);
            return string.Join("/", names);
        }

 internal static string Hover(InjectorRig rig) => $"{FeedwaterFit.Valve.Label}: {rig.PumpValve:P0} open, {Describe(rig.PumpFlow)} · {Readout.Pressure(rig.PumpFlow.Gauge)}";

        /// <summary>The same for the status log, with its make.</summary>
        internal static string Status(InjectorRig rig) => $"{FeedwaterFit.Valve.Label} ({rig.PumpName}): {rig.PumpValve:P0} open, {Describe(rig.PumpFlow)}";

        /// <summary>The pump and heater in a few words.</summary>
        internal static string Describe(FeedPumpFlow flow)
        {
            switch (flow.State)
            {
                case FeedPumpState.Off:
                    return $"shut; heater {Readout.Temperature(flow.HeaterTemperature)}";
                case FeedPumpState.Feeding:
                    return $"feeding {Readout.Mass(flow.WaterIn)}/s at {Readout.Temperature(flow.FeedTemperature)}";
                case FeedPumpState.Choked:
                    return $"drifting: choked to half, {Readout.Mass(flow.WaterIn)}/s at {Readout.Temperature(flow.FeedTemperature)}";
                case FeedPumpState.Racing:
                    return "RACING: the heater's water is flashing (ease it before hooking up or shutting off)";
                case FeedPumpState.LostSuction:
                    return "LOST SUCTION: shut it, get water, and open it again to prime it";
                case FeedPumpState.Tripped:
                    return "TRIPPED on overspeed: shut it a few seconds to reset it";
                default:
                    return flow.State.ToString();
            }
        }
    }

    /// <summary>
    /// Points a lever's feeder at a new port once the game has bound the
    /// cab's controls, two frames after the cab loads; if the game bound it
    /// to the old port first, it is unbound and bound again.
    /// </summary>
    internal sealed class FeederRebinder : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<InteractablePortFeeder, Port> BoundPort =
            AccessTools.FieldRefAccess<InteractablePortFeeder, Port>("port");

        private InteractablePortFeeder feeder;
        private Port port;

        public void Bind(InteractablePortFeeder portFeeder, Port simPort)
        {
            feeder = portFeeder;
            port = simPort;
        }

        private IEnumerator Start()
        {
            for (var i = 0; i < 5; i++)
                yield return null;
            if (feeder == null || port == null || GetComponent<ControlImplBase>() == null)
                yield break;
            var bound = BoundPort(feeder);
            if (bound == port)
                yield break;
            if (bound != null)
                feeder.Deinit();
            feeder.Init(port, null);
            yield return null;
            feeder.SetupControlChangedListeners();
        }
    }

    /// <summary>
    /// What the fireman hears of the pump, of real
    /// recordings (<see cref="FeedPumpVoice"/>): a Worthington's hot pump's
    /// muffled strokes; an Elesco's rush. Losing the suction, the turbine runs away to a shriek.
    /// Under the cab on the fireman's side. Until 2026-12-02 the game's own
    /// air pump and dynamo clips, re-pitched, which a player took for those
    /// (tracker #122).
    /// </summary>
    internal sealed class FeedPumpSounds : MonoBehaviour
    {
        // A steady level, which the sound multiplies on the audio thread, so
        // the source's distance and panning stay the game's (as ChuffSynth's).
        private static AudioClip steady;

        private InjectorRig rig;
        private AudioSource source;
        private volatile FeedPumpVoice synth;

        public static void Attach(TrainCar car, InjectorRig rig, FeedHeaterType type, Transform near)
        {
            var sounds = car.GetComponentInChildren<FeedPumpSounds>(true);
            if (sounds == null)
            {
                var go = new GameObject("[RealisticFiring feed pump sounds]");
                go.transform.SetParent(car.transform, false);
                // The source first, so the sound is made on it.
                var source = go.AddComponent<AudioSource>();
                sounds = go.AddComponent<FeedPumpSounds>();
                sounds.source = source;
                sounds.Build(car);
            }
            sounds.rig = rig;
            if (sounds.synth == null || sounds.type != type)
            {
                sounds.type = type;
                sounds.synth = new FeedPumpVoice(FeedPumpClips.BuiltIn, type, AudioSettings.outputSampleRate, (uint)(car.ID ?? "").GetHashCode());
            }
            var local = car.transform.InverseTransformPoint(near.position);
            sounds.transform.localPosition = new Vector3(Mathf.Sign(local.x) * Mathf.Max(1f, Mathf.Abs(local.x)), Mathf.Max(0.5f, local.y - 1.3f), local.z);
        }

        private FeedHeaterType type;

        private void Build(TrainCar car)
        {
            var mixer = car.interior != null
                ? car.interior.GetComponentsInChildren<AudioSource>(true).Select(s => s.outputAudioMixerGroup).FirstOrDefault(g => g != null)
                : null;
            if (steady == null)
            {
                var rate = AudioSettings.outputSampleRate;
                steady = AudioClip.Create("RF feed pump steady", rate, 1, rate, false);
                var ones = new float[rate];
                for (var i = 0; i < ones.Length; i++)
                    ones[i] = 1f;
                steady.SetData(ones, 0);
            }
            source.clip = steady;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 40f;
            source.dopplerLevel = 0f;
            source.outputAudioMixerGroup = mixer;
        }

        private void Update()
        {
            var voice = synth;
            if (rig == null || voice == null || source == null)
                return;
            var flow = rig.PumpFlow;
            var speed = flow.Speed;
            voice.Speed = speed;
            voice.SuctionLost = flow.State == FeedPumpState.LostSuction;
            var scale = Mathf.Max(0f, Main.Settings.FeedPumpVolume);
            var volume = speed > 0.02f ? scale * (voice.SuctionLost ? 0.25f * Mathf.Clamp01(speed / 1.5f) : Mathf.Lerp(0.06f, 0.2f, Mathf.Clamp01(speed))) : 0f;
            source.volume = volume;
            if (volume > 0.005f && !source.isPlaying)
                source.Play();
            else if (volume <= 0.005f && source.isPlaying)
                source.Stop();
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            var voice = synth;
            if (voice == null || channels < 1)
            {
                System.Array.Clear(data, 0, data.Length);
                return;
            }
            for (var i = 0; i + channels <= data.Length; i += channels)
            {
                var sample = voice.Next();
                for (var c = 0; c < channels; c++)
                    data[i + c] *= sample;
            }
        }
    }
}
