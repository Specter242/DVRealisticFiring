using System.Collections.Generic;
using System.Linq;
using DV.Simulation.Cars;
using DV.Simulation.Controllers;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using LocoSim.Resources;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
#if !PUBLIC_RELEASE
using RealisticFiring.Diagnostics;
#endif
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.Sim
{
    // The valve positions are saved by the cab. Only the fireman knows who opened the second feed.
    internal readonly struct FiremanSave
    {
        private const string SecondKey = "rfFiremanSecondInjector";
        internal readonly FiremanMode Mode;
        internal readonly bool OwnsSecond;

        internal FiremanSave(FiremanMode mode, bool ownsSecond)
        {
            Mode = mode;
            OwnsSecond = mode != FiremanMode.Off && ownsSecond;
        }

        internal static FiremanSave Read(JObject data)
        {
            var token = data[RealisticFirebox.FiremanSaveKey];
            var saved = token?.Type == JTokenType.Integer ? (int)token : 0;
            var mode = System.Enum.IsDefined(typeof(FiremanMode), saved) ? (FiremanMode)saved : FiremanMode.Off;
            return new FiremanSave(mode, data[SecondKey]?.Type == JTokenType.Boolean && (bool)data[SecondKey]);
        }

        internal void Write(JObject data)
        {
            if (Mode != FiremanMode.Off)
                data[RealisticFirebox.FiremanSaveKey] = (int)Mode;
            if (OwnsSecond)
                data[SecondKey] = true;
        }
    }

 internal sealed class FiremanRig
    {
        // Standing: slower than this, in m/s. Braking: either brake past this.
        private const float StandingSpeed = 0.3f;
        private const float BrakesOff = 0.1f;

        // How fast he moves each control, in its travel per second: the door
        // swings open in a third of a second, a lever takes a second or so
        // end to end, and a valve's wheel two.
        private const float DoorPace = 3f;
        private const float LeverPace = 1.2f;
        private const float ValvePace = 0.5f;

        // The road: read every this often, in s, while moving faster than
        // this, in m/s. For the fire he looks at what the train will be on
        // 45 to 90 s out (300 m to 2.5 km), for the water from there to five
        // minutes out (to 6 km), the hardest 200 m stretch counting; the
        // grade he is on is the next 150 m.
        private const float RoadEvery = 2f;
        private const float RoadFromSpeed = 2f;
        private const float FireLeadTime = 90f;
        private const float WaterLeadTime = 300f;
        private const float Stretch = 200f;
        private const float NowStretch = 150f;
        private const float RoadSpacing = 20f;

        // For the glass, the steepest 100 m the engine's front meets within the
        // water's lead: the engine tilts with the grade under it, not a long
        // stretch's average.
        private const float TiltStretch = 100f;

        // A skilled fireman's first reckoning of his engine's pull at full
        // work: its rated steam at about 0.3 MJ of pull a kg. He learns the
        // rest from steady running.
        private const float PullPerSteam = 0.3e6f;

        // He hears the work over a few seconds; running counts as steady when
        // speed and work hold within these over one reading of the road.
        private const float WorkHearTime = 3f;
        private const float SteadySpeed = 0.3f;
        private const float SteadyWork = 0.05f;

        // He cannot throw through a door the player has shut.
        private const float DoorOpenEnough = 0.3f;

        private static readonly AccessTools.FieldRef<PortReference, Port> ReferencedPort =
            AccessTools.FieldRefAccess<PortReference, Port>("port");
        private static readonly AccessTools.FieldRef<Boiler, float> SafetyValveOpeningPressure =
            AccessTools.FieldRefAccess<Boiler, float>("safetyValveOpeningPressure");

        private static readonly Dictionary<TrainCar, FiremanRig> ByCar = new Dictionary<TrainCar, FiremanRig>();

        private readonly SimController controller;
        private readonly Boiler boiler;
        private readonly List<ReciprocatingSteamEngine> engines;
        // The auxiliaries he hears: the blast pipe's blower, the air pumps, the dynamo.
        private readonly SteamExhaust exhaust;
        private readonly List<SteamCompressor> airPumps;
        private readonly List<Dynamo> dynamos;
        private readonly RealisticStoker stoker;
        private readonly ResourceContainer sand;
        private readonly FiremanHand door;
        private readonly FiremanHand injector;
        private readonly FiremanHand injectorSteam;
        private readonly FiremanHand secondInjector;
        private readonly FiremanHand secondInjectorSteam;
        private bool secondOn;
        private float secondResumeUntil;
        private readonly FiremanHand pump;
        private readonly FiremanHand blower;
        private readonly FiremanHand damper;
        private readonly FiremanHand blowdown;
        private readonly FiremanHand glassBlow;
        private readonly FiremanHand jets;
        private FiremanHand firingValve;
        private readonly FiremanHand atomizer;
        private readonly FiremanHand heater;
        private FiremanHand stokerThrottle;
        private FiremanHand stokerLever;
        private FiremanHand[] stokerJets;
        private float clock;
        private float nextTableHook;
        private float lastDoor;
        private RoadReckoner reckoner;
        private float lastTick;
        private float roadClock;
        private float heardWork;
        private float lastSpeed;
        private float lastWork;

        // The road read for a player firing by hand, only while his advice is
        // looked at: until this long after the last look, in s.
        private const float LookedAtFor = 5f;
        private readonly RoadAdvisor advisor = new RoadAdvisor();
        private float lookedAt = float.NegativeInfinity;
        private bool advising;

        // What he did since his last line in the log while the player was
        // not aboard: to find why he stops firing with the player in
        // another loco (whydidimake, Discord, 2026-10-16).
#if !PUBLIC_RELEASE
        private const float AwayLogEvery = 30f;
        private float awayClock;
        private int awayThrows;
        private float awayCoal;
        private int awayRefused;
        private int awayWanted;
#endif

        private FiremanRig(TrainCar car, SimController controller, Boiler boiler, List<ReciprocatingSteamEngine> engines,
            SteamExhaust exhaust, RealisticFirebox coal, RealisticOilFirebox oil)
        {
            Car = car;
            Firebox = coal;
            OilFirebox = oil;
            CoalFireman = coal != null ? new AutoFireman() : null;
            OilFireman = coal == null && oil != null ? new AutoOilFireman() : null;
            this.controller = controller;
            this.boiler = boiler;
            this.engines = engines;
            this.exhaust = exhaust;
            var flow = controller.simFlow;
            airPumps = flow.OrderedSimComps.OfType<SteamCompressor>().ToList();
            dynamos = flow.OrderedSimComps.OfType<Dynamo>().ToList();
            var doorId = controller.firebox != null ? controller.firebox.fireboxDoorPortId : null;
            door = new FiremanHand("door", flow.TryGetPort(doorId, out var doorPort, canBeNullOrEmpty: true) ? Control(doorPort) : null, DoorPace);
            // The first cab injector valve: the only one on most locos, the
            // right-hand one on the JK3, whose two valves feed through a sum.
            var rig = InjectorRig.TryGet(boiler, out var found) ? found : null;
            injector = new FiremanHand("injector", rig != null && rig.Circuits.Count > 0
                ? rig.Circuits[0].Feed
                : InjectorRig.FiremanControl(boiler, car?.carLivery?.id, flow.OrderedSimComps), LeverPace);
            // Its own steam valve, where it has one: the feed hand then works its water valve.
            var steamValve = rig != null && rig.Circuits.Count > 0 && !rig.Circuits[0].FixedWater ? rig.Circuits[0].SteamValve : null;
            injectorSteam = steamValve != null ? new FiremanHand("injector steam", Control(steamValve), DoorPace) : null;
            // The other side's, on an engine with two: his backup when the first,
            // wide open, cannot hold the glass (tracker #244).
            secondInjector = rig != null && rig.Circuits.Count > 1
                ? new FiremanHand("second injector", Control(rig.Circuits[1].Feed), LeverPace)
                : null;
            var secondSteamValve = rig != null && rig.Circuits.Count > 1 && !rig.Circuits[1].FixedWater ? rig.Circuits[1].SteamValve : null;
            secondInjectorSteam = secondSteamValve != null ? new FiremanHand("second injector steam", Control(secondSteamValve), DoorPace) : null;
            // The valve port is there with the pump built, bought or not (an upgrade's), so his hand is ready once it is.
            pump = rig != null && rig.PumpValvePort != null ? new FiremanHand("feed pump", Control(rig.PumpValvePort), ValvePace) : null;
            blowdown = new FiremanHand("blowdown", Control(boiler.blowdownControl), LeverPace);
            glassBlow = TryCockRig.TryGet(car, out var tryCocks)
                ? new FiremanHand("glass cock", Control(tryCocks.PortOf(TryCockRig.GlassBottom)), LeverPace)
                : null;
            blower = new FiremanHand("blower", exhaust != null ? Control(exhaust.blowerControl) : null, ValvePace);
            damper = new FiremanHand("damper", exhaust != null ? Control(exhaust.damperControl) : null, LeverPace);
            // The over-fire jets' globe valve, where the engine can have them.
            jets = coal != null && coal.Character.Jets != null
                   && flow.TryGetPort(RealisticFirebox.JetsControl.PortId, out var jetsPort, canBeNullOrEmpty: true)
                ? new FiremanHand("over-fire jets", Control(jetsPort), ValvePace)
                : null;
            if (OilFireman != null)
            {
                atomizer = new FiremanHand("atomizer", Control(oil.AtomizerPort), ValvePace);
                heater = new FiremanHand("oil heater", Control(oil.HeaterPort), ValvePace);
            }
            stoker = coal != null ? flow.OrderedSimComps.OfType<RealisticStoker>().FirstOrDefault() : null;
            // The loco's sand, which the oil fireman throws through the peep hole.
            sand = oil != null ? flow.OrderedSimComps.OfType<ResourceContainer>().FirstOrDefault(c => c.resourceType == ResourceContainerType.SAND) : null;
        }

        public TrainCar Car { get; }

        /// <summary>The coal firebox he fires, or null on an oil burner.</summary>
        public RealisticFirebox Firebox { get; }

        /// <summary>The oil burner he fires, or null on a coal engine.</summary>
        public RealisticOilFirebox OilFirebox { get; }

        public AutoFireman CoalFireman { get; }

        public AutoOilFireman OilFireman { get; }

        /// <summary>The fireman, coal or oil.</summary>
        public AutoFiremanBase Fireman => (AutoFiremanBase)CoalFireman ?? OilFireman;

        /// <summary>The road ahead as he last read it.</summary>
        public RoadView Road { get; private set; }

        /// <summary>The road ahead as the fireman reads it, for the log and his window.</summary>
        internal struct RoadView
        {
            public bool Known;
            public float GradeNow;
            public float GradeSoon;
            public float GradeAhead;
            public bool Forward;
            public float SteepestClimb;
            public float SteepestDescent;
            public float FireLead;
            public float WaterLead;
            public float Mass;
            public float WorkSoon;
            public float WorkAhead;
        }

        /// <summary>What he read and did on the last tick he worked; on a multiplayer guest, what is shown of the host's.</summary>
        public FiremanReadings Readings => Fireman.Readings;

        /// <summary>The boiler's pressure as its gauge port reads it, bar absolute: on a multiplayer guest too, where no pressure comes in <see cref="Readings"/>.</summary>
        public float BoilerPressure => boiler.pressureReadOut.Value;
        public FiremanActions Actions => Fireman.Actions;

        /// <summary>The current water as the cab glass and F6 show it.</summary>
        public float GlassShown => GaugeGlass.Read(Car, boiler.waterLevelReadOut.id, boiler.waterLevelReadOut.Value);

        /// <summary>The fireman's holding target on that same visible glass scale.</summary>
        public float GlassTargetShown
        {
            get
            {
                // Back to boiler height, then as the cab's indicator shows it, just as for F6.
                var crown = BoilerWaterRig.TryGet(boiler, out var water) ? water.CrownSheetLevelNormalized : 0.6f;
                return GaugeGlass.Read(Car, boiler.waterLevelReadOut.id, Scale(crown).Level(Fireman.GlassTarget));
            }
        }

        // The cab glass he reads the water on.
        private GlassScale Scale(float crown) =>
            GlassScale.For(crown, boiler.steamOutletNormalizedWaterLevel, GaugeGlass.Range(Car, boiler.waterLevelReadOut.id));

        private IEnumerable<FiremanHand> AllHands =>
            new[] { door, injector, injectorSteam, secondInjector, secondInjectorSteam, pump, blower, damper, blowdown, glassBlow, jets, firingValve, atomizer, heater, stokerThrottle, stokerLever }
                .Concat(stokerJets ?? new FiremanHand[0])
                .Where(h => h != null);

        /// <summary>The controls he works, and whether the player has one of them.</summary>
        public IEnumerable<(string Name, bool Fitted, float YieldLeft)> Hands =>
            AllHands.Select(h => (h.Name, h.Port != null, h.YieldLeft(clock)));

        /// <summary>The controls the player has for now, and for how long yet, in s; on a game following the loco, its simulator's word (<see cref="MirrorHeld"/>).</summary>
        public IReadOnlyList<(string Name, float Left)> Held =>
            Net.Follows(Car)
                ? mirroredHeld ?? new (string Name, float Left)[0]
                : Hands.Where(h => h.YieldLeft > 0f).Select(h => (h.Name, h.YieldLeft)).ToArray();

        private IReadOnlyList<(string Name, float Left)> mirroredHeld;

        /// <summary>On a multiplayer guest: the controls the host's fireman leaves to a player for now.</summary>
        internal void MirrorHeld(IReadOnlyList<(string Name, float Left)> held) => mirroredHeld = held;

        /// <summary>Whether his orders and call are known here: a game following the loco has them from its simulator's first word on.</summary>
        internal bool OrdersKnown => mirroredHeld != null || !Net.Follows(Car);

        /// <summary>
        /// Gives a coal-fired loco its fireman. Returns a line for the log,
        /// or null when the loco has no boiler.
        /// </summary>
        public static string Attach(TrainCar car, SimController controller, RealisticFirebox firebox)
        {
            var rig = Create(car, controller, firebox, null);
            if (rig == null)
                return null;
            firebox.Fireman = rig;
            if (firebox.SavedFiremanMode != FiremanMode.Off)
                rig.Restore(firebox.SavedFireman);
            return rig.Ready();
        }

        /// <summary>Gives an oil burner its fireman. Returns a line for the log, or null when the loco has no boiler.</summary>
        public static string AttachOil(TrainCar car, SimController controller, RealisticOilFirebox oil)
        {
            var rig = Create(car, controller, null, oil);
            if (rig == null)
                return null;
            oil.Fireman = rig;
            if (oil.SavedFiremanMode != FiremanMode.Off)
                rig.Restore(oil.SavedFireman);
            return rig.Ready();
        }

        private static FiremanRig Create(TrainCar car, SimController controller, RealisticFirebox coal, RealisticOilFirebox oil)
        {
            var flow = controller.simFlow;
            var boiler = flow.OrderedSimComps.OfType<Boiler>().FirstOrDefault();
            if (boiler == null)
                return null;
            var engines = flow.OrderedSimComps.OfType<ReciprocatingSteamEngine>().ToList();
            var exhaust = flow.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();
            var rig = new FiremanRig(car, controller, boiler, engines, exhaust, coal, oil);
            PruneDestroyedCars();
            ByCar[car] = rig;
            return rig;
        }

        private string Ready()
        {
            var missing = Hands.Where(h => !h.Fitted).Select(h => h.Name).ToList();
            return (OilFireman != null ? "oil fireman ready" : stoker != null ? "fireman ready, with the stoker" : "fireman ready") +
                   (missing.Count > 0 ? $" (no hand on the {string.Join(", ", missing)})" : "");
        }

        /// <summary>Other fireman mods that are running, which would fight this one; null when none.</summary>
        public static string Rivals { get; private set; }

        /// <summary>Notes other fireman mods (FiremanAssist, DV_Fireman) at load, and warns.</summary>
        public static void NoteRivals()
        {
            var rivals = UnityModManagerNet.UnityModManager.modEntries
                .Where(m => m.Active && m.Info.Id != Main.Mod.Info.Id && m.Info.Id.IndexOf("fireman", System.StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(m => m.Info.DisplayName ?? m.Info.Id)
                .ToList();
            Rivals = rivals.Count > 0 ? string.Join(", ", rivals) : null;
            if (Rivals != null)
                Main.Mod.Logger.Warning($"{Rivals} is running too: its fireman and this one will fight over the fire; use one");
        }

        public static bool TryGet(TrainCar car, out FiremanRig rig)
        {
            rig = null;
            return car != null && ByCar.TryGetValue(car, out rig);
        }

        /// <summary>
        /// The fireman the player is with on <paramref name="car"/>: its own,
        /// or a coupled loco's, the one the player was last in between two.
        /// </summary>
        public static bool TryGetTended(TrainCar car, out FiremanRig rig) =>
            TryGet(CarCouplings.Tended(car, ByCar), out rig);

        internal FiremanSave Save() => new FiremanSave(Fireman.Mode, secondOn
            && !secondInjector.Yielded(clock) && secondInjectorSteam?.Yielded(clock) != true);

        internal void Restore(FiremanSave saved)
        {
            SetMode(saved.Mode);
            secondOn = saved.OwnsSecond && secondInjector != null;
            secondResumeUntil = secondOn ? clock + InjectorRig.ResumeSeconds : 0f;
        }

        internal void AfterWatch()
        {
            Fireman.AfterWatch();
            foreach (var hand in AllHands)
                hand.Release();
        }

        /// <summary>Sets his mode, giving every control back to him.</summary>
        public void SetMode(FiremanMode mode)
        {
            Fireman.Mode = mode;
            if (mode == FiremanMode.Off)
                secondOn = false;
            foreach (var hand in AllHands)
                hand.Release();
            Main.Mod?.Logger.Log($"{Car.ID}: fireman {mode}");
        }

        /// <summary>Runs on the host's sim tick, after the fire's.</summary>
        public void Step(float dt)
        {
#if PUBLIC_RELEASE
            StepCore(dt);
#else
            var start = PerfMeter.Start();
            try { StepCore(dt); }
            finally { PerfMeter.Stop(PerfSection.Fireman, start); }
#endif
        }

        private void StepCore(float dt)
        {
            clock += dt;
            lastTick = dt;
            if (!(dt > 0f))
                return;
            if (Fireman.Mode == FiremanMode.Off)
            {
                Fireman.StandBy(dt);
                AdviseOnRoad();
                return;
            }
            advising = false;
            var readings = Read();
            var actions = CoalFireman != null
                ? CoalFireman.Step(dt, Firebox.Model, readings)
                : OilFireman.Step(dt, OilFirebox.Model, readings);
            Fireman.Worked(readings, actions);

#if !PUBLIC_RELEASE
            // The whole statement inside the directive: with only its body
            // inside, a public build made the coal fireman's work below that
            // statement's body, done only on a tick he threw a shovelful
            // (1.24.0 to 1.25.0: the stoker and its jets left where they were,
            // the oil fireman's valves never worked).
            if (actions.Shovelful > 0f)
                awayWanted++;
#endif
            if (CoalFireman != null)
            {
                // The scoop from the tender as he opens the door for a throw.
                if (actions.Door >= 1f && lastDoor < 1f && CoalFireman.RoundLeft > 0)
                    FiremanSounds.Scoop(Car, Firebox);
                lastDoor = actions.Door;
                if (actions.Shovelful > 0f)
                    Throw(actions.Shovelful, actions.Aim);
                if (actions.Shake.HasValue)
                    Firebox.ShakeGrate(actions.Shake.Value);
                if (actions.Rake.HasValue)
                    Firebox.Rake(actions.Rake.Value);
                if (readings.HasStoker)
                    WorkStoker(actions);
            }
            else
            {
                // The firing valve is the oil feed's control, which joins the
                // firebox as the sim starts.
                if (firingValve == null && OilFirebox.Feed != null)
                    firingValve = new FiremanHand("firing valve", Control(OilFirebox.Feed.ControlPort), ValvePace);
                // Never under the valve's stop; to shut it he takes the stop out.
                firingValve?.Work(OilFirebox.Stop.ForFireman(actions.FiringValve), clock);
                atomizer?.Work(actions.Atomizer, clock);
                heater?.Work(actions.Heater, clock);
                if (actions.Sand > 0f)
                    ThrowSand(actions.Sand);
            }

            door.Work(actions.Door, clock);
            // His injector's tender water valve, open before he works it.
            if (actions.Injector > 0f && InjectorRig.TryGet(boiler, out var rig))
                rig.OpenTenderValve(0);
            injector.Work(actions.Injector, clock);
            injectorSteam?.Work(actions.InjectorSteam, clock);
            WorkSecondInjector(actions);
            pump?.Work(actions.Pump, clock);
            blower.Work(actions.Blower, clock);
            damper.Work(actions.Damper, clock);
            blowdown.Work(actions.Blowdown, clock);
            glassBlow?.Work(actions.GlassBlowCock, clock);
            jets?.Work(actions.OverFireJets, clock);
#if !PUBLIC_RELEASE
            LogAway(dt, readings);
#endif
        }

#if !PUBLIC_RELEASE
        // Every half minute with the player not aboard, a line on what he
        // did and what held him back.
        private void LogAway(float dt, FiremanReadings readings)
        {
            if (PlayerManager.Car == Car || Main.Settings.FireStatusLogInterval <= 0f)
            {
                awayClock = 0f;
                awayThrows = awayRefused = awayWanted = 0;
                awayCoal = 0f;
                return;
            }
            if ((awayClock += dt) < AwayLogEvery)
                return;
            var yielded = string.Join(", ", Hands.Where(h => h.YieldLeft > 0f).Select(h => $"{h.Name} {h.YieldLeft:F0} s"));
            var player = PlayerManager.Car != null ? PlayerManager.Car.ID : "on foot";
            Main.Mod.Logger.Log($"{Car.ID} fireman ({Fireman.Mode}) with the player not aboard ({player}): " +
                                $"{awayWanted} throws wanted, {awayThrows} made ({awayCoal:F1} kg), {awayRefused} refused at the door; " +
                                $"door {(door.Port != null ? door.Port.Value : -1f):F2}, yielded to the player: {(yielded.Length > 0 ? yielded : "none")}; " +
                                $"pressure {readings.Pressure:F1} bar, glass {readings.Glass:P0}, work {readings.Work:P0}, tender coal {readings.TenderCoal:F0} kg" +
                                (Firebox != null ? $", fire {Firebox.Model.CoalMass:F0} kg" : "") +
                                (readings.HasStoker && Firebox != null
                                    ? $", stoker engine {Firebox.StokerEngineSpeed:P0} {(stoker != null ? stoker.Direction.ToString().ToLowerInvariant() : "")} feeding {(Firebox.LastStoker is StokerFlow flow ? flow.Fed / Mathf.Max(1e-4f, lastTick) : 0f):F2} kg/s" +
                                      (stoker != null ? $", {stoker.CoalReached:F0} kg of coal at it from {stoker.CoalFrom}" : "")
                                    : "") +
                                $"; cab {(Car.loadedInterior != null ? "loaded" : "not loaded")}");
            awayClock = 0f;
            awayThrows = awayRefused = awayWanted = 0;
            awayCoal = 0f;
        }
#endif

        // Leave a player-opened injector alone. After loading, the saved cab controls can
        // arrive several ticks after the firebox, just as they can for Injector.Resume.
        internal void WorkSecondInjector(FiremanActions actions)
        {
            var wanted = actions.SecondInjector > 0f || actions.SecondInjectorSteam > 0f;
            if (secondInjector == null || !wanted && !secondOn)
                return;
            bool Open() => secondInjector.Port?.Value > InjectorSpec.OpenThreshold || secondInjectorSteam?.Port?.Value > 0f;
            if (!wanted && clock < secondResumeUntil &&
                (!(secondInjector.Port?.Value > InjectorSpec.OpenThreshold) || secondInjectorSteam?.Port?.Value <= 0f))
                return;
            secondResumeUntil = 0f;
            if (actions.SecondInjector > 0f && InjectorRig.TryGet(boiler, out var both))
                both.OpenTenderValve(1);
            secondInjector.Work(actions.SecondInjector, clock);
            secondInjectorSteam?.Work(actions.SecondInjectorSteam, clock);
            secondOn = wanted || Open();
        }

        // The stoker's engine throttle, operating lever, and jets.
        private void WorkStoker(FiremanActions actions)
        {
            if (actions.ClearStokerTable && clock >= nextTableHook && Firebox != null
                && Firebox.ClearStokerTable() > 0f)
                nextTableHook = clock + 4f;
            if (stokerThrottle == null)
            {
                var flow = controller.simFlow;
                stokerThrottle = new FiremanHand("stoker engine", Control(stoker.ThrottlePort), ValvePace);
                stokerLever = new FiremanHand("stoker lever",
                    flow.TryGetPort(StokerJetControls.Reverse.PortId, out var lever, canBeNullOrEmpty: true) ? Control(lever) : null, DoorPace);
                stokerJets = StokerJetControls.Valves
                    .Select(v => new FiremanHand(v.Label.ToLowerInvariant(),
                        flow.TryGetPort(v.PortId, out var port, canBeNullOrEmpty: true) ? Control(port) : null, ValvePace))
                    .ToArray();
            }
            stokerThrottle.Work(actions.StokerThrottle, clock);
            stokerLever.Work(actions.StokerDirection == StokerDirection.Forward ? 1f
                : actions.StokerDirection == StokerDirection.Reverse ? 0f : 0.5f, clock);
            for (var i = 0; i < stokerJets.Length; i++)
            {
                var jet = StokerJetControls.Valves[i].Jet;
                var want = jet == null ? actions.MasterJet : actions.Jet(jet.Value);
                stokerJets[i].Work(want, clock);
            }
        }

        private FiremanReadings Read()
        {
            BoilerWaterRig.TryGet(Car, out var water);
            InjectorRig.TryGet(boiler, out var rig);
            var pressure = water != null ? water.BoilerPressure : rig != null ? rig.BoilerPressure : 1f;
            var crown = water != null ? water.CrownSheetLevelNormalized : 0.6f;
            var glass = Scale(crown);
            var level = water != null ? water.GlassLevel : boiler.waterLevelReadOut.Value;

            // What he can perceive of the engine: the exhaust's beats against
            // its rated steam (he knows his engine), the booster's among them
            // (its exhaust leaves by the stack, #351), and the engineer's
            // throttle and reverser. Never the steam it draws.
            var work = HearEngines(out var rated);
            var throttle = 0f;
            var reverser = 0f;
            foreach (var engine in engines)
            {
                throttle = Mathf.Max(throttle, engine.throttleControl.Value);
                reverser = Mathf.Max(reverser, Mathf.Abs(engine.reverserControl.Value));
            }
            var road = ReadRoad(work, rated, Car.GetForwardSpeed());
            // In gear, he hears the booster's beats with the engine's; idling
            // or blowing its cocks, it is steam like an auxiliary's.
            var booster = RealisticBooster.TryGet(Car, out var fittedBooster) && fittedBooster.Fitted ? fittedBooster : null;
            var boosterBeats = booster != null && booster.Model.InGear ? Booster.StackSteam(booster.Flow, booster.Model.Spec) : 0f;
            if (rated > 0f)
                work += boosterBeats / rated;
            var (tilt, tiltHigh, tiltLow) = GlassTilts(glass);

            var brakes = Car.brakeSystem;
            var braked = brakes != null && (brakes.trainBrakePosition > BrakesOff || brakes.independentBrakePosition > BrakesOff);
            var standing = Mathf.Abs(Car.GetForwardSpeed()) < StandingSpeed;

            var jet = rig != null && rig.Circuits.Count > 0 ? rig.Circuits[0].Injector : null;
            var secondJet = secondInjector != null && secondInjector.Port != null && rig != null && rig.Circuits.Count > 1 ? rig.Circuits[1].Injector : null;
            var injectorState = jet != null ? jet.State
                : injector.Port != null && injector.Port.Value > InjectorSpec.OpenThreshold ? InjectorState.Working : InjectorState.Off;
            var stokerModel = stoker != null && stoker.ThrottlePort != null ? stoker.Model : null;
            var thermalShockEnabled = water != null ? water.ThermalShockActive : (Main.Settings == null || Main.Settings.BoilerThermalShock);
            var hasSuperheater = EngineSuperheater.TryGet(Car, out var sh);
            var superheaterCareEnabled = hasSuperheater ? sh.SuperheaterCareActive : (Main.Settings == null || Main.Settings.SuperheaterCare);
            var hasGlassCocks = water != null && water.HasGlassCocks;
            var trueGlass = hasGlassCocks && water.HasTrueSurface
                ? glass.Read(water.TrueSurfaceLevel)
                : glass.Read(level);
            return new FiremanReadings
            {
                Pressure = pressure,
                SafetyValve = SafetyValveOpeningPressure(boiler),
                BurstPressure = SafetyValveFit.BurstPressure(boiler),
                Work = work,
                FullWorkSteam = rated,
                RoadKnown = road.Known,
                WorkSoon = road.WorkSoon,
                WorkAhead = road.WorkAhead,
                GlassMass = water != null ? water.MassOver(glass.Span) : 0f,
                Throttle = throttle,
                Cutoff = reverser,
                Braking = braked,
                Standing = standing,
                StartupMultiplier = Firebox != null ? Firebox.StartupMultiplier : 1f,
                AuxiliarySteam = AuxiliarySteam(),
                BoosterSteam = booster != null ? Mathf.Max(0f, booster.Flow.SteamUsed - boosterBeats) : 0f,
                Glass = glass.Read(level),
                Crown = glass.Crown,
                GlassTilt = tilt,
                GlassTiltHigh = tiltHigh,
                GlassTiltLow = tiltLow,
                TenderWater = rig != null ? rig.TenderWater : boiler.water.Value,
                TenderCoal = OilFirebox != null ? OilFirebox.Feed != null ? OilFirebox.Feed.TenderFuel : 0f : TenderCoal(),
                Injector = injectorState,
                InjectorLever = injector.Port != null ? injector.Port.Value : 0f,
                InjectorFixedWater = jet != null && rig.Circuits[0].FixedWater,
                InjectorSteamValve = injectorSteam != null && injectorSteam.Port != null,
                InjectorSteam = injectorSteam != null && injectorSteam.Port != null ? injectorSteam.Port.Value : 0f,
                HasSecondInjector = secondJet != null,
                SecondInjector = secondJet != null ? secondJet.State : InjectorState.Off,
                SecondInjectorLever = secondJet != null ? secondInjector.Port.Value : 0f,
                SecondInjectorFixedWater = secondJet != null && rig.Circuits[1].FixedWater,
                SecondInjectorSteamValve = secondJet != null && secondInjectorSteam != null && secondInjectorSteam.Port != null,
                SecondInjectorSteam = secondJet != null && secondInjectorSteam != null && secondInjectorSteam.Port != null ? secondInjectorSteam.Port.Value : 0f,
                InjectorCrack = jet != null ? jet.Spec.CrackOpening : 0.2f,
                InjectorStartPressure = jet != null ? jet.Spec.StartPressure : InjectorSpec.DefaultStartPressure,
                InjectorFullFeed = jet != null ? jet.FullDelivery(pressure) : 4f,
                InjectorLeast = jet != null ? jet.Spec.LeastShare(pressure) : 0f,
                HasPump = rig != null && rig.Pump != null && pump?.Port != null,
                Pump = rig != null ? rig.PumpFlow.State : FeedPumpState.Off,
                PumpFullFeed = rig != null && rig.Pump != null ? rig.Pump.Spec.Capacity : 0f,
                HasStoker = stokerModel != null,
                StokerJammed = stokerModel != null && stokerModel.Jammed,
                StokerTableLoaded = Firebox != null && Firebox.StokerTableLoaded,
                StokerEnginePressure = Firebox?.LastStoker?.EnginePressure ?? 0f,
                StokerEngineSpeed = Firebox?.StokerEngineSpeed ?? 0f,
                StokerThrottle = stoker?.ThrottlePort?.Value ?? 0f,
                StokerWorkingPressure = stokerModel?.Spec.EngineWorkingPressure ?? 0f,
                StokerRunningForward = stoker != null && stoker.Direction == StokerDirection.Forward,
                StokerFullFeed = stokerModel != null ? stokerModel.Spec.MaxFeedRate : 0f,
                Sand = OilFirebox != null ? SandAvailable() : 0f,
                Solids = water != null ? water.Water.Concentration : 0f,
                FoamingSolids = water != null && Main.Settings.BoilerWaterImpurities ? water.Water.FoamingConcentration : 0f,
                HasGlassCocks = hasGlassCocks,
                GlassChoke = hasGlassCocks ? water.GlassChoke.Choke : 0f,
                GlassBlowing = hasGlassCocks && water.GlassChoke.Blowing,
                TimeSinceGlassBlow = hasGlassCocks ? water.GlassChoke.TimeSinceBlowThrough : 0f,
                HasTryCockGlass = hasGlassCocks && water.HasTrueSurface,
                TryCockGlass = trueGlass,
                ShovelMass = ShovelfulMass(),
                BoilerTemperature = water != null ? water.WaterTemperature : 0f,
                ThermalShockEnabled = thermalShockEnabled,
                WarmingTooFast = thermalShockEnabled && water != null && water.ThermalShock.WarmingTooFast,
                SuperheaterCareEnabled = superheaterCareEnabled,
                SuperheaterHot = superheaterCareEnabled && hasSuperheater && !sh.Model.Spec.Saturated
                    && (sh.Model.Overheating || sh.Model.ApproachingOverheat
                        || throttle < Drifting.CrackedThrottle && sh.Model.WantsDamperCheck),
            };
        }

        // The exhaust's beats against the engines' rated steam, kg/s.
        private float HearEngines(out float rated)
        {
            var exhaust = 0f;
            rated = 0f;
            foreach (var engine in engines)
            {
                exhaust += engine.exhaustFlowReadOut.Value;
                rated += engine.maxFlowReadOut.Value;
            }
            return rated > 0f ? Mathf.Max(0f, exhaust) / rated : 0f;
        }

        // The steam the auxiliaries take from the boiler now, kg/s: the air
        // pumps (he hears them pound), the dynamo, and the blower as he has it
        // open, only what the boiler gives it (not a shed's blower line).
        private float AuxiliarySteam()
        {
            var steam = 0f;
            foreach (var pump in airPumps)
                steam += Mathf.Max(0f, pump.steamConsumptionReadOut.Value);
            foreach (var dynamo in dynamos)
                steam += Mathf.Max(0f, dynamo.steamConsumptionReadOut.Value);
            if (exhaust != null)
            {
                if (BlowerFit.TryGet(exhaust, out var draft))
                {
                    BlowerFit.NozzleSteam(exhaust, draft, out var fromBoiler);
                    steam += fromBoiler;
                }
                else
                    steam += BlowerFit.BlowerSteam(exhaust);
            }
            return steam;
        }

        // The glass's shift from the engine's tilt, in glass shares: now, and
        // the most and least on the road ahead with the water at his usual
        // level, its climbs and descents turned to the engine's front up or
        // down by the way it is going.
        private (float Now, float High, float Low) GlassTilts(GlassScale glass)
        {
            var now = BoilerWaterRig.GlassShiftNow(boiler) / glass.Span;
            if (!Road.Known)
                return (now, 0f, 0f);
            var usual = glass.Level(AutoFiremanBase.GlassGoal);
            float On(float grade) => BoilerWaterRig.GlassShift(boiler, usual, grade) / glass.Span;
            var climb = float.IsNaN(Road.SteepestClimb) ? 0f : Road.SteepestClimb;
            var descent = float.IsNaN(Road.SteepestDescent) ? 0f : Road.SteepestDescent;
            return Road.Forward ? (now, On(climb), On(descent)) : (now, On(-descent), On(-climb));
        }

        /// <summary>
        /// What the road ahead asks of a player firing by hand, or null: with
        /// the fireman working it is his to see to, and a game that only
        /// follows the loco (a multiplayer guest's) does not hear the engine
        /// work, so says nothing.
        /// </summary>
        public Advice? RoadAdvice(DisplayUnits units)
        {
            if (Fireman.Mode != FiremanMode.Off || Net.Follows(Car))
                return null;
            lookedAt = clock;
            return advising ? advisor.Say(units) : null;
        }

        // With the fireman off and his player looking, the road read as he
        // reads it and as often.
        private void AdviseOnRoad()
        {
            if (clock - lookedAt > LookedAtFor)
            {
                advising = false;
                return;
            }
            if (!advising)
            {
                advising = true;
                advisor.Reset();
            }
            ReadRoad(HearEngines(out var rated), rated, Car.GetForwardSpeed());
        }

        // The road ahead: every few seconds while moving, its grades, turned
        // into the work they will take by what he has learned of his engine.
        private RoadView ReadRoad(float work, float rated, float speed)
        {
            var dt = lastTick;
            heardWork += (work - heardWork) * Mathf.Min(1f, dt / WorkHearTime);
            roadClock += dt;
            if (roadClock < RoadEvery)
                return Road;
            var step = roadClock;
            roadClock = 0f;
            var v = Mathf.Abs(speed);
            if (v < RoadFromSpeed)
            {
                advisor.Reset();
                return Road = default(RoadView);
            }

            var fireLead = Mathf.Clamp(v * FireLeadTime, 300f, 2500f);
            var waterLead = Mathf.Clamp(v * WaterLeadTime, 1000f, 6000f);
            var road = RoadScout.Ahead(Car, speed > 0f, waterLead + Stretch, RoadSpacing);
            var mass = RoadScout.TrainMass(Car);
            var now = RoadAhead.Grade(road, 0f, NowStretch);
            var soon = RoadAhead.Steepest(road, 0.5f * fireLead, fireLead, Stretch);
            var ahead = RoadAhead.Steepest(road, fireLead, waterLead, Stretch);

            if (reckoner == null)
                reckoner = new RoadReckoner(Mathf.Max(1f, rated) * PullPerSteam);
            var steady = Mathf.Abs(v - lastSpeed) < SteadySpeed && Mathf.Abs(heardWork - lastWork) < SteadyWork;
            reckoner.Learn(step, heardWork, mass, v, now, steady);
            lastSpeed = v;
            lastWork = heardWork;
            if (advising)
                advisor.Read(new RoadReading
                {
                    Road = road, Reckoner = reckoner, Work = heardWork, Mass = mass, Speed = v, GradeNow = now,
                    FireLead = fireLead, WaterLead = waterLead, Stretch = Stretch, Glass = GlassShown, Elapsed = step,
                });

            var known = !float.IsNaN(now) && !float.IsNaN(soon);
            var workSoon = known ? reckoner.WorkAt(heardWork, mass, v, now, soon) : 0f;
            return Road = new RoadView
            {
                Known = known,
                GradeNow = now,
                GradeSoon = soon,
                GradeAhead = ahead,
                Forward = speed > 0f,
                SteepestClimb = RoadAhead.Steepest(road, 0f, waterLead, TiltStretch),
                SteepestDescent = RoadAhead.SteepestDescent(road, 0f, waterLead, TiltStretch),
                FireLead = fireLead,
                WaterLead = waterLead,
                Mass = mass,
                WorkSoon = workSoon,
                WorkAhead = known && !float.IsNaN(ahead) ? reckoner.WorkAt(heardWork, mass, v, now, ahead) : workSoon,
            };
        }

        // His shovelful, a full one at the setting's largest but never under
        // a normal 3 kg (always a real one; the stock shovel's 36 kg on the
        // S282 at the setting's 0 is gone). The player's mouse wheel picks
        // only the player's own.
        private float ShovelfulMass() => Core.ShovelSize.Fireman(Main.EffectiveShovelful);

        // Tender coal as it goes on the fire: the pile's mass over the
        // firebox's consumption multiplier, as the game's shovel moves it.
        private float TenderCoal()
        {
            var pile = Pile();
            return pile != null ? pile.CoalAvailable() / Multiplier : 0f;
        }

        private float Multiplier =>
            controller.firebox != null && controller.firebox.coalConsumptionMultiplier > 0f ? controller.firebox.coalConsumptionMultiplier : 1f;

        // The loco's own coal pile, or its tender's, as the game's keyboard shoveling finds it.
        private CoalPileSimController Pile()
        {
            var pile = controller.coalPile;
            if (pile == null && Car.rearCoupler != null && Car.rearCoupler.coupledTo != null)
                pile = Car.rearCoupler.coupledTo.train.SimController?.coalPile;
            return pile;
        }

        private void Throw(float mass, GrateZone aim)
        {
            var pile = Pile();
            if (pile == null || door.Port != null && door.Yielded(clock) && door.Port.Value < DoorOpenEnough)
            {
#if !PUBLIC_RELEASE
                awayRefused++;
#endif
                return;
            }
            var taken = pile.TryRemoveCoal(mass * Multiplier) / Multiplier;
            if (taken <= 0f)
                return;
#if !PUBLIC_RELEASE
            awayThrows++;
            awayCoal += taken;
#endif
            Firebox.DeliverShovelful(taken, aim);
            FiremanSounds.Throw(Car, Firebox);
        }

        private float SandAvailable() => sand != null ? Mathf.Max(0f, sand.amountReadOut.Value) : 0f;

        private void ThrowSand(float kg)
        {
            var taken = sand != null ? Mathf.Min(kg, Mathf.Max(0f, sand.amountReadOut.Value)) : 0f;
            if (taken <= 0f)
                return;
            sand.consumeExtIn.Value = taken;
            OilFirebox.ThrowSand(taken);
        }

        // A cab control's port, if it is one he can work.
        internal static Port Control(PortReference reference)
        {
            var port = reference != null && reference.IsConnected ? ReferencedPort(reference) : null;
            return Control(port);
        }

        private static Port Control(Port port) => port != null && port.type == PortType.EXTERNAL_IN ? port : null;

        private static void PruneDestroyedCars()
        {
            foreach (var car in ByCar.Keys.Where(car => car == null).ToList())
                ByCar.Remove(car);
        }
    }
}
