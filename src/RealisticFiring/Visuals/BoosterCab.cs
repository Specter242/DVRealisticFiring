using System.Collections.Generic;
using System.Linq;
using DV;
using DV.CabControls;
using DV.Simulation.Ports;
using LocoSim.Implementations;
using RealisticChuffs;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal static class BoosterCab
    {
        private const string RootName = "[RealisticFiring booster controls]";
        private const string ReverserPort = "reverser.CONTROL_EXT_IN";
        private const string SourceLatch = "Right/Sand";
        private const string SourceLatchControl = "C_Sand";
        private static readonly string[] LatchNotches = { "Down", "Up" };

        // Per-locomotive booster wall placements and car-frame seats live in
        // LocomotiveProfiles (Cab.BoosterPlacement and Cab.BoosterCarSeat).

        /// <summary>Car-frame seats set on the seating bench this session, by livery; ahead of profiles.</summary>
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, Vector3> DevCarSeats = new Dictionary<string, Vector3>();
#endif

        /// <summary>Where the cluster is pinned in the car's frame for <paramref name="livery"/>, if it is.</summary>
        internal static Vector3? CarSeatFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.BoosterCarSeat
            ?? (MakerFitRegistry.TryGetBoosterCarSeat(livery, out var maker) ? maker : (Vector3?)null);
#else
            DevCarSeats.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.BoosterCarSeat
            ?? (MakerFitRegistry.TryGetBoosterCarSeat(livery, out var maker) ? maker : (Vector3?)null);
#endif
        private static readonly Vector3 DefaultPlacement = new Vector3(0f, 115f, 0f);

        // Where the controls go by the reverser for a livery not pinned in the car's frame.
        internal static Vector3 PlacementFor(string livery) =>
            LocomotiveProfiles.For(livery)?.Cab.BoosterPlacement
            ?? (MakerFitRegistry.TryGetBoosterReverserOffset(livery, out var maker) ? maker : DefaultPlacement);

        /// <summary>The cluster's root in a cab, for the seating bench.</summary>
        internal const string Root = RootName;

        // How far in from the reverser to start looking for the wall, and how far to look, m.
        private const float WallSearchStart = 0.4f;
        private const float WallSearch = 1.2f;
        private const float FallbackWallOutboard = 0.12f;

        // The cluster in its own frame: x along the wall, y up, z into the
        // wall, which is at Wall; m.
        private const float Wall = 0.035f;
        private static readonly Vector3 GaugeAt = new Vector3(0f, 0.11f, 0.015f);
        private static readonly Vector3 LatchAt = new Vector3(-0.07f, -0.04f, Wall);

        // The S282's sander lever is 2 cm thick, its pivot on its mounting
        // face (its −x side) and its body toward +x. A quarter turn about the
        // vertical puts that face on the wall and the lever flush along it.
        // Written out so the adapter check can initialize BoosterCab without Unity's native Euler icall.
        private static readonly Quaternion LatchOnWall = new Quaternion(0f, 0.70710678f, 0f, 0.70710678f);
        private static readonly Vector3 IdleAt = new Vector3(0.07f, -0.04f, -0.012f);
        private const float LabelDrop = 0.06f;
        private const float BodyFront = -0.004f;
        private const float BodyRadius = 0.014f;
        private const float PlateOnWall = 0.002f;

        /// <summary>Builds the controls in a newly loaded cab. Returns a line for the log, or null.</summary>
        public static string Attach(TrainCar car, Transform interior)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            if (car == null || interior == null || interior.Find(RootName) != null
                || !RealisticBooster.TryGet(car, out var booster))
                return null;
            TrackInterior(car, interior);
            // The S282's booster not yet bought: no controls, until it is (EnsureFitted).
            if (!booster.Fitted)
                return "the booster is not fitted (an upgrade at a career manager): no controls in the cab";
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            if (flow == null || !flow.TryGetPort(BoosterFit.Latch.PortId, out var latchPort) || !flow.TryGetPort(BoosterFit.Idle.PortId, out var idlePort))
                return null;

            // The engineer's reverser: the one furthest to the right.
            var anchor = interior.GetComponentsInChildren<InteractablePortFeeder>(false)
                .Where(f => f.portId == ReverserPort)
                .Select(f => f.transform)
                .OrderByDescending(t => car.transform.InverseTransformPoint(t.position).x)
                .FirstOrDefault();
            var pinned = CarSeatFor(car.carLivery.id);
            if (anchor == null && !pinned.HasValue)
                return "no reverser in the cab to place the booster controls by";
            if (!Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var livery) || livery.interiorPrefab == null)
                return $"no {StokerCab.SourceLivery} cab to take controls from";
            var cabPrefab = livery.interiorPrefab.transform;
            var sourceValve = cabPrefab.Find(StokerCab.SourceValve);
            var sourceControl = sourceValve != null ? sourceValve.Find(StokerCab.SourceControl) : null;
            var sourceLabel = cabPrefab.Find(StokerCab.SourceLabel);
            var sourceLatch = cabPrefab.Find(SourceLatch);
            if (sourceControl == null || sourceLatch == null || sourceLatch.Find(SourceLatchControl) == null)
                return $"no valve or sander lever in the {StokerCab.SourceLivery} cab to copy";

            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(interior, false);

            // Upright on the side wall by the reverser, facing into the cab.
            var frame = root.transform;
#if !PUBLIC_RELEASE
            var devBoosterOverride = DevCarSeats.ContainsKey(car.carLivery.id);
#else
            const bool devBoosterOverride = false;
#endif
            var boosterModel = LocomotiveProfiles.For(car)?.Cab.Fittings?.Booster;
            if (boosterModel is ModeledFitting bm && bm.Source == FittingModelSource.S282
                && (!bm.UsesCarSeat || pinned.HasValue)
                && (!bm.HonorDevOverride || !devBoosterOverride)
                && S282CabFittingsModel.TryGet(bm.Key, out var fitting) && fitting.Wheel != null && fitting.Latch != null && fitting.Gauge != null)
            {
                var cab = CabFrame.Of(car);
                frame.SetPositionAndRotation(cab.TransformPoint(bm.UsesCarSeat ? pinned.Value : fitting.Origin), cab.rotation * fitting.Turn);
                fitting.AttachMeshes(root, frame, bm.UseDonorMaterial ? cabPrefab : interior, bm.Key);

                var modeledLatch = PlaceLatch(sourceLatch, frame, latchPort, booster, S282ManifoldModel.V(fitting.Latch.At));
                var wheelSeat = new GameObject("wheel seat").transform;
                wheelSeat.SetParent(frame, false);
                wheelSeat.localPosition = S282ManifoldModel.V(fitting.Wheel.At);
                wheelSeat.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(fitting.Wheel.Axis));
                var modeledIdle = StokerCab.PlaceWheel(sourceValve, wheelSeat, Vector3.zero, BoosterFit.Idle, idlePort, fitting.Wheel.Scale);
                modeledIdle.GetComponent<HoverName>().Source = () => $"{BoosterFit.Idle.Label}: " + (idlePort.Value > 0.5f
                    ? $"Idling (latch locked out; warm {booster.Model.Warmth:P0})"
                    : $"Running (warm {booster.Model.Warmth:P0})");

                var modeledLabels = 0;
                if (sourceLabel != null && fitting.Plates != null)
                {
                    foreach (var p in fitting.Plates)
                    {
                        var pf = new GameObject("plate seat " + p.Text).transform;
                        pf.SetParent(frame, false);
                        pf.localPosition = S282ManifoldModel.V(p.At);
                        pf.localRotation = S282ManifoldModel.Facing(-S282ManifoldModel.V(p.Facing));
                        if (StokerCab.PlaceLabel(sourceControl, sourceLabel, pf, frame, pf.localPosition, p.Text, p.Scale))
                            modeledLabels++;
                    }
                }

                var modeledGauge = StokerGauges.BuildOne(frame, cabPrefab, S282ManifoldModel.V(fitting.Gauge.At), PressureDial.Booster, () => booster.Flow.InletPressure);
                root.SetActive(true);
                modeledGauge.WriteScales();
                BoosterSounds.Attach(car, booster, frame);
                var modeledLocal = car.transform.InverseTransformPoint(frame.position);
                return $"booster controls (modeled wall stand) at ({modeledLocal.x:F2}, {modeledLocal.y:F2}, {modeledLocal.z:F2}) m in the car frame, " +
                       $"latch {(modeledLatch != null ? "placed" : "missing")}, {modeledLabels} labels, {modeledGauge.Count} gauge";
            }

            float side;
            string where;
            if (pinned is Vector3 at)
            {
                side = at.x < 0f ? -1f : 1f;
                var cab = CabFrame.Of(car);
                frame.rotation = Quaternion.LookRotation(cab.right * side, cab.up);
                frame.position = cab.TransformPoint(at);
                where = "pinned in the car frame";
            }
            else
            {
                var mount = anchor.parent != null ? anchor.parent : anchor;
                var seat = PlacementFor(car.carLivery.id);
                var reverser = car.transform.InverseTransformPoint(mount.position);
                side = reverser.x < 0f ? -1f : 1f;
                var floor = InjectorOverflow.TryFindCabFloor(car, out var deck) ? deck : reverser.y;
                var into = car.transform.right * side;
                var looking = car.transform.TransformPoint(new Vector3(reverser.x - side * WallSearchStart, floor + seat.y / 100f, reverser.z + seat.x / 100f));
                var onWall = CabRay.TryHit(car, looking, into, WallSearch, out var toWall, out var wall);
                if (!onWall)
                    toWall = WallSearchStart + FallbackWallOutboard;
                frame.rotation = Quaternion.LookRotation(into, car.transform.up);
                frame.position = looking + into * (toWall + seat.z / 100f - Wall);
                where = $"by '{anchor.name}' ({seat.x:F0} cm along from the reverser, {seat.y:F0} cm above the floor, {seat.z:F1} cm out, " +
                        $"wall {(onWall ? $"'{wall.name}'" : "not found; guessed")})";
            }

            var latch = PlaceLatch(sourceLatch, frame, latchPort, booster);
            var idle = StokerCab.PlaceWheel(sourceValve, frame, IdleAt, BoosterFit.Idle, idlePort);
            var bodyFront = StokerCab.BodyFrontTo(idle, frame, BodyFront);
            StokerCab.Pipe(frame, "body idling valve", new Vector3(IdleAt.x, IdleAt.y, Wall), new Vector3(IdleAt.x, IdleAt.y, bodyFront), BodyRadius);
            var idleHover = idle.GetComponent<HoverName>();
            idleHover.Source = () => $"{BoosterFit.Idle.Label}: " + (idlePort.Value > 0.5f
                ? $"Idling (latch locked out; warm {booster.Model.Warmth:P0})"
                : $"Running (warm {booster.Model.Warmth:P0})");
            var labels = 0;
            // The plates lie on the wall, their faces standing proud of it.
            if (latch != null && StokerCab.PlaceLabel(sourceControl, sourceLabel, idle, frame, new Vector3(LatchAt.x, LatchAt.y - LabelDrop, Wall - PlateOnWall), "BOOSTER LATCH"))
                labels++;
            if (StokerCab.PlaceLabel(sourceControl, sourceLabel, idle, frame, new Vector3(IdleAt.x, IdleAt.y - LabelDrop, Wall - PlateOnWall), "IDLING VALVE"))
                labels++;
            var plates = BringPlatesOut(car, frame);
            var gauge = StokerGauges.BuildOne(frame, cabPrefab, GaugeAt, PressureDial.Booster, () => booster.Flow.InletPressure);

            root.SetActive(true);
            gauge.WriteScales();
            BoosterSounds.Attach(car, booster, frame);
            var local = car.transform.InverseTransformPoint(frame.position);
            return $"booster controls on the {(side < 0f ? "left" : "right")} wall at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m in the car frame, {where}, " +
                   $"latch {(latch != null ? "placed" : "missing")}, idling valve's body {(Wall - bodyFront) * 100f:F1} cm, {labels} labels{plates}, {gauge.Count} gauge";
        }

        private static readonly Dictionary<TrainCar, Transform> Interiors = new Dictionary<TrainCar, Transform>();
        private static readonly Dictionary<TrainCar, string> CheckedGuids = new Dictionary<TrainCar, string>();
        private static float nextCheck;
        private static int fittedVersion = -1;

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
                    return true;
                CheckedGuids.TryGetValue(car, out var prev);
                if (!System.String.Equals(prev, Upgrades.Fittings.CarGuidOf(car), System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Builds an upgrade's booster controls in a loaded cab once it is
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
            foreach (var car in Interiors.Keys.ToList())
            {
                var interior = car != null && car.loadedInterior != null ? car.loadedInterior.transform : null;
                if (car == null || interior == null || interior != Interiors[car] || !RealisticBooster.TryGet(car, out var booster))
                {
                    Untrack(car);
                    continue;
                }
                CheckedGuids[car] = Upgrades.Fittings.CarGuidOf(car);
                var root = interior.Find(RootName);
                if (root != null && !booster.Fitted)
                {
                    Object.DestroyImmediate(root.gameObject);
                    Main.Mod.Logger.Log($"{car.ID}: the booster is no longer fitted; its controls are taken out of the cab");
                    continue;
                }
                if (root != null || !booster.Fitted)
                    continue;
                var result = Attach(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log(refit ? $"{car.ID}: the booster fitted; {result}" : $"{car.ID}: the cab had lost its booster controls; {result}");
            }
        }

        /// <summary>Rebuilds the controls in every loaded cab, as the seating bench moves them.</summary>
        public static void RebuildLoaded()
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
                if (old == null)
                    continue;
                Object.DestroyImmediate(old.gameObject);
                var result = Attach(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log($"{car.LogName()}: {result}");
            }
        }

        // The plates lie flat on the wall's surface. Where the cluster is pinned in the car's frame, the wall at a
        // plate's height can stand a few millimeters in front of the cluster's own plane: on the S282 both plates sat
        // about 5 mm inside the wall, unseen (job 3269), while the levers and wheel, standing out, showed. Each plate
        // looks for the wall in front of it and comes out onto it; it never goes further in. Returns a note for the
        // log.
        private static string BringPlatesOut(TrainCar car, Transform frame)
        {
            const float Look = 0.1f;
            var moved = 0;
            foreach (Transform child in frame)
            {
                if (!child.name.StartsWith("label "))
                    continue;
                var at = frame.InverseTransformPoint(child.position);
                var from = frame.TransformPoint(new Vector3(at.x, at.y, at.z - Look));
                if (!CabRay.TryHit(car, from, frame.forward, Look + 0.05f, out var distance, out _))
                    continue;
                var surface = at.z - Look + distance;
                if (surface - PlateOnWall >= at.z)
                    continue;
                child.position = frame.TransformPoint(new Vector3(at.x, at.y, surface - PlateOnWall));
                moved++;
            }
            return moved > 0 ? $" ({moved} brought out onto the wall)" : "";
        }

        // The latch: the S282's sander lever with two notches, Down and Up.
        private static Transform PlaceLatch(Transform source, Transform frame, Port port, RealisticBooster booster, Vector3? at = null)
        {
            var holder = Object.Instantiate(source.gameObject, frame, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = BoosterFit.Latch.Id;
            var control = holder.Find(SourceLatchControl);
            holder.rotation = frame.rotation * LatchOnWall * Quaternion.Inverse(control.localRotation);
            holder.position += frame.TransformPoint(at ?? LatchAt) - control.position;

            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => StokerCab.InputComponents.Contains(c.GetType().Name) || c.GetType().Name == "PercentageControlNames")
                         .ToList())
                Object.DestroyImmediate(input);
            var spec = control.GetComponent<DV.CabControls.Spec.Lever>();
            if (spec != null)
            {
                // The sander lever rests upright at its first notch and swings back along the wall, so "Down" stood
                // upright and "Up" leaned back (insertname52, Nexus, 2026-11-22: "the booster latch is facing up but
                // the lable says its down"; job 3266). Turned back about its own hinge by its whole swing, Up is the
                // upright pose and Down leans forward and low, so raising the latch lifts the handle. Before the
                // control spawns, so its hinge takes this as its rest.
                var swing = (spec.jointLimitMax - spec.jointLimitMin) * (spec.invertDirection ? -1f : 1f);
                holder.RotateAround(control.position, control.TransformDirection(spec.jointAxis), -swing);
                spec.notches = LatchNotches.Length;
                spec.useSteppedJoint = true;
                spec.steppedValueUpdate = true;
            }
            control.gameObject.AddComponent<DV.HUD.NotchedControlCustomNames>().customNames = LatchNotches;
            var feeder = control.GetComponent<InteractablePortFeeder>();
            if (feeder == null)
            {
                Object.DestroyImmediate(holder.gameObject);
                return null;
            }
            feeder.portId = BoosterFit.Latch.PortId;
            control.gameObject.AddComponent<SimControlBinder>().Bind(feeder, port);
            control.gameObject.AddComponent<HoverName>().Source = () => $"{BoosterFit.Latch.Label}: {booster.IdleReason ?? Describe(booster.Flow, port.Value > 0.5f)} · {ShownUnits.Readout.Pressure(booster.Flow.InletPressure)}";
            return control;
        }

        /// <summary>The booster's state in a few words, for the latch's hover (the Engine page's row is <see cref="BoosterReadout"/>).</summary>
        internal static string Describe(BoosterFlow flow, bool latched)
        {
            switch (flow.State)
            {
                case BoosterState.Working:
                    return "Up, working" + Warnings(flow);
                case BoosterState.CocksOpen:
                    return "Up, in gear, cylinder cocks open" + Warnings(flow);
                case BoosterState.Idling:
                    return "Down, idling out of gear";
                default:
                    return latched ? "Up" : "Down";
            }
        }

        private static string Warnings(BoosterFlow flow) =>
            (flow.Overspeed ? " (OVERSPEED: cut it out)" : "") +
            (flow.Slipping ? " (trailer wheels slipping: knock it out)" : "") +
            (flow.Priming ? " (priming: water in the cylinders)" : "") +
            (flow.Backing ? " (backing in gear!)" : "");
    }

    /// <summary>
    /// What the crew hears of the booster: its exhaust, four soft beats a
    /// crank turn (<see cref="BoosterVoice"/>); the cylinder cocks blowing while they are open; and
    /// the gears clashing. Lives under the cab on the car body.
    /// </summary>
    internal sealed class BoosterSounds : MonoBehaviour
    {
        private const string CocksClip = "Steam_CylinderCock_02";
        internal const float Reach = 60f;
        private const string ClashClip = "GearGrind_02";

        private RealisticBooster booster;
        private BoosterExhaust exhaust;
        private AudioSource gears;
        private AudioSource cocks;
        private AudioClip clash;
        private int clashes;

        public static void Attach(TrainCar car, RealisticBooster booster, Transform near)
        {
            var sounds = car.GetComponentInChildren<BoosterSounds>(true);
            if (sounds == null)
            {
                var go = new GameObject("[RealisticFiring booster sounds]");
                go.transform.SetParent(car.transform, false);
                sounds = go.AddComponent<BoosterSounds>();
                sounds.Build(car);
            }
            sounds.booster = booster;
            sounds.clashes = booster.Clashes;
            // Under the cab, on the centerline, about where the trailer axle is.
            var local = car.transform.InverseTransformPoint(near.position);
            sounds.transform.localPosition = new Vector3(0f, Mathf.Max(0.5f, local.y - 1.6f), local.z);
        }

        private void Build(TrainCar car)
        {
            clash = GameClips.Named(ClashClip);
            var mixer = car.interior != null
                ? car.interior.GetComponentsInChildren<AudioSource>(true).Select(s => s.outputAudioMixerGroup).FirstOrDefault(g => g != null)
                : null;
            gears = Source(null, mixer, loop: false);
            // On an object of its own: the sound it makes is the whole of what its object plays.
            var host = new GameObject("[RealisticFiring booster exhaust]");
            host.transform.SetParent(transform, false);
            var source = Source(host, ChuffSynth.Steady(), mixer, loop: true);
            source.priority = 0;
            exhaust = host.AddComponent<BoosterExhaust>();
            exhaust.Begin(source, car);
            cocks = Source(GameClips.Named(CocksClip), mixer, loop: true);
        }

        private AudioSource Source(AudioClip clip, UnityEngine.Audio.AudioMixerGroup mixer, bool loop) => Source(gameObject, clip, mixer, loop);

        private static AudioSource Source(GameObject on, AudioClip clip, UnityEngine.Audio.AudioMixerGroup mixer, bool loop)
        {
            var source = on.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = Reach;
            source.dopplerLevel = 0f;
            source.outputAudioMixerGroup = mixer;
            return source;
        }

        private void Update()
        {
            if (booster == null)
            {
                if (exhaust != null)
                    exhaust.Work(false, default, new BoosterSpec());
                return;
            }
            var flow = booster.Flow;
            var working = flow.State == BoosterState.Working || flow.State == BoosterState.CocksOpen || flow.State == BoosterState.Idling;

            exhaust.Work(working && flow.BeatRate > 0f, flow, booster.Model.Spec);

            SetLoop(cocks, flow.CocksOpen ? 0.15f : 0f);

            if (booster.Clashes != clashes)
            {
                clashes = booster.Clashes;
                if (clash != null)
                    gears.PlayOneShot(clash, 1f);
            }
        }

        private static void SetLoop(AudioSource source, float volume)
        {
            if (source == null || source.clip == null)
                return;
            source.volume = volume;
            if (volume > 0.01f && !source.isPlaying)
                source.Play();
            else if (volume <= 0.01f && source.isPlaying)
                source.Stop();
        }
    }

    /// <summary>
    /// The booster's synthesized exhaust (<see cref="BoosterVoice"/>): its
    /// source plays a steady level, which this multiplies on the audio thread.
    /// </summary>
    internal sealed class BoosterExhaust : MonoBehaviour
    {
        // How long after the voice shuts its source keeps playing, s.
        private const float FadesWithin = 0.5f;

        private AudioSource source;
        private TrainCar car;
        private BoosterVoice voice;
        private volatile System.Exception failure;
        private bool failed;
        private float shutAt;

        /// <summary>The last block's RMS, before distance and panning.</summary>
        internal double LastLevel => voice != null ? voice.LastLevel : 0.0;

        internal void Begin(AudioSource steady, TrainCar on)
        {
            source = steady;
            car = on;
        }

        internal void Work(bool working, BoosterFlow flow, BoosterSpec spec)
        {
            if (failure != null)
            {
                Faults.Report("the booster's exhaust", car, failure);
                failure = null;
                failed = true;
            }
            if (voice == null)
                voice = new BoosterVoice(spec, AudioSettings.outputSampleRate, 10);
            var listener = PlayerManager.ActiveCamera != null ? PlayerManager.ActiveCamera.transform : null;
            var near = listener == null || (listener.position - transform.position).sqrMagnitude < BoosterSounds.Reach * BoosterSounds.Reach;
            var heard = working && near && !failed;
            voice.Set(flow.BeatRate, flow.InletPressure, spec.Cutoff);
            voice.InCab = PlayerManager.Car == car ? 1f : 0f;
            voice.Open = heard ? 1f : 0f;
            if (heard)
            {
                shutAt = Time.time;
                if (!source.isPlaying && source.isActiveAndEnabled)
                    source.Play();
            }
            else if (source.isPlaying && Time.time - shutAt > FadesWithin)
            {
                source.Stop();
            }
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (voice == null)
                return;
            try
            {
                voice.Fill(data, channels);
            }
            catch (System.Exception e)
            {
                failure = e;
                System.Array.Clear(data, 0, data.Length);
            }
        }
    }
}
