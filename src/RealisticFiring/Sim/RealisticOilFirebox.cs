using System.Collections.Generic;
using System.Linq;
using DV.JObjectExtstensions;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// Drop-in replacement for the stock firebox on an oil burner (see
    /// <see cref="OilBurnerFit"/>), driving an <see cref="OilFire"/>. Keeps
    /// the stock component ID, ports, port references, and save keys. The
    /// loco's own stoker control is the firing valve, read through the
    /// <see cref="OilFeed"/> that stands in for its stoker; the atomizer and
    /// oil heater are the mod's valves; the draft is the stock exhaust's, its
    /// dampers included. The stock ignite request (the game's lighter held at
    /// the open fire door) stands for the lit waste a crew threw in.
    /// </summary>
    internal sealed class RealisticOilFirebox : SimComponent
    {
        internal SmokeFees SmokeFees { get; } = new SmokeFees();

        /// <summary>Town smoke's fee: on the stock meter, or at the career manager on an owned engine.</summary>
        internal OwnedEngineFees Fees { get; }
        internal WatchOrder Order { get; }

        // A burner the watchman shut between firings still needs his
        // attention on the next skip. One left cold by the player does not.
        internal bool BetweenFirings { get; private set; }
        private const string SpotKey = "rfBetweenFirings";

        /// <summary>How the engine was fired on its current or last run.</summary>
        internal EngineRun Run { get; } = new EngineRun(oil: true);

        private const string BrickSaveKey = "rfBrick";
        private const string OilTemperatureSaveKey = "rfOilTemp";
        private const string FlueSootSaveKey = "rfFlueSoot";
        private const string VaporSaveKey = "rfVapor";
        private const string ValveStopSaveKey = "rfValveStop";
        private const string OwedSaveKey = "rfOilOwed";

        private const float StartupMultiplierBase = 25f;

        // A flareback's black cloud clears over this time, in s.
        private const float FlarebackSmokeTime = 3f;

        /// <summary>A shed's steam line, from its stationary boiler: 100 psi, in absolute bar.</summary>
        public const float SteamLinePressure = 1f + 100f / 14.5038f;

        private static readonly AccessTools.FieldRef<PortReference, Port> ReferencedPort =
            AccessTools.FieldRefAccess<PortReference, Port>("port");

        private static readonly Dictionary<TrainCar, RealisticOilFirebox> ByCar = new Dictionary<TrainCar, RealisticOilFirebox>();

        private readonly float startupMaxPressure;
        private readonly PortReference intakeWaterContent;
        private readonly PortReference airFlow;
        private readonly PortReference forwardSpeed;
        private readonly PortReference boilerPressure;
        private readonly PortReference boilerTemperature;
        private readonly PortReference boilerBrokenState;

        private readonly Port coalLevelReadOut;
        private readonly Port coalLevelNormalizedReadOut;
        private readonly Port coalControlExtIn;
        private readonly Port coalEnvDamage;
        private readonly Port ignitionExtIn;
        private readonly Port extinguishExtIn;

        /// <summary>
        /// Takes back a request to put the fire out not yet carried out: the
        /// career manager's service sets the engine's controls to neutral,
        /// its power off among them, and on a steam engine that puts the fire
        /// out (Patches.ServiceFirePatch). Returns whether one was pending.
        /// </summary>
        internal bool KeepFire()
        {
            if (extinguishExtIn.Value != 1f)
                return false;
            extinguishExtIn.Value = 0f;
            return true;
        }
        private readonly Port heatReadOut;
        private readonly Port fireOnReadOut;
        private readonly Port smokeDensityReadOut;
        private readonly Port combustionRateNormalizedReadOut;
        private readonly Port temperatureReadOut;
        private readonly Port oxygenAvailabilityReadOut;

        private Port doorPort;
        private Port atomizerPort;
        private Port heaterPort;
        private Port shopSteamPort;
        private Port peepHolePort;
        private float standCheck;

        /// <summary>
        /// How far a shed stand's blower line in the engine's connection is
        /// open, 0 to 1 (checks outside the game set it).
        /// </summary>
        internal static System.Func<TrainCar, SteamExhaust, float> HouseLineOf =
            (car, exhaust) => exhaust != null ? Shed.ShedConnections.BlowerLine(exhaust) : 0f;

        /// <summary>Whether a stand's blower line reaches the car's connection (checks outside the game set it).</summary>
        internal static System.Func<TrainCar, bool> StandReachesOf = Shed.ShedConnections.StandReaches;

        /// <summary>The car's exhaust, whose connection the blower line goes in (checks outside the game set it).</summary>
        internal static System.Func<TrainCar, SteamExhaust> ExhaustOf =
            car => FlowOf(car)?.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();

        private static SimulationFlow FlowOf(TrainCar car) =>
            car != null && car.SimController != null ? car.SimController.SimulationFlow : null;

        private ReciprocatingSteamEngine engine;
        private SteamExhaust exhaustSim;
        private bool found;
        private bool resolved;
        private bool restored;

        public RealisticOilFirebox(FireboxDefinition fDef, TrainCar car)
            : base(fDef.ID)
        {
            Car = car;
            Fees = new OwnedEngineFees(car);
            Order = new WatchOrder(car);
            SmokeFees.Fees = Fees;
            blankedDoor = StockOilConversion.IsOil(car);
            peepHoleShare = blankedDoor ? LocomotiveProfiles.For(car)?.OilPeepholeAreaShare ?? PeepHoleShare : 0f;
            startupMaxPressure = fDef.startupMaxPressure;
            Model = new OilFire(new FireboxParameters(
                fDef.maxCoalCapacity,
                fDef.burnTime,
                fDef.efficiencyAtMaxCombustion,
                fDef.coalDumpRate,
                fDef.combustionRateSmoothTime,
                fDef.temperatureSmoothTime));

            // Same ports, IDs, and default values as the stock Firebox.
            intakeWaterContent = AddPortReference(fDef.intakeWaterContent);
            AddPortReference(fDef.coalDumpControl, 0.5f);
            AddPort(fDef.coalCapacityReadOut, fDef.maxCoalCapacity);
            coalLevelReadOut = AddPort(fDef.coalLevelReadOut);
            coalLevelNormalizedReadOut = AddPort(fDef.coalLevelNormalizedReadOut);
            coalControlExtIn = AddPort(fDef.coalControlExtIn);
            coalEnvDamage = AddPort(fDef.coalEnvDamage);
            ignitionExtIn = AddPort(fDef.ignitionExtIn);
            extinguishExtIn = AddPort(fDef.extinguishExtIn);
            airFlow = AddPortReference(fDef.airFlow);
            heatReadOut = AddPort(fDef.heatReadOut);
            AddPort(fDef.coalDumpFlowNormalizedReadOut);
            fireOnReadOut = AddPort(fDef.fireOnReadOut);
            smokeDensityReadOut = AddPort(fDef.smokeDensityReadOut);
            combustionRateNormalizedReadOut = AddPort(fDef.combustionRateNormalizedReadOut);
            temperatureReadOut = AddPort(fDef.temperatureReadOut, 100f);
            forwardSpeed = AddPortReference(fDef.forwardSpeed);
            boilerPressure = AddPortReference(fDef.boilerPressure);
            boilerTemperature = AddPortReference(fDef.boilerTemperature, 100f);
            boilerBrokenState = AddPortReference(fDef.boilerBrokenState);
            oxygenAvailabilityReadOut = AddPort(fDef.oxygenAvailabilityReadOut);

            coalControlExtIn.ValueUpdatedInternally += OnShovelDelivered;

            if (car != null)
            {
                foreach (var stale in ByCar.Keys.Where(c => c == null).ToList())
                    ByCar.Remove(stale);
                ByCar[car] = this;
                // Its feed, if built first; one built after joins this.
                OilFeed.Of(car)?.Join(this);
            }
        }

        public TrainCar Car { get; }

        public override bool HasSaveData => true;

        public OilFire Model { get; }

        /// <summary>The feed standing in for the loco's stoker, once it has made itself known.</summary>
        public OilFeed Feed
        {
            get => feed;
            set
            {
                feed = value;
                SettleOwed();
            }
        }

        private OilFeed feed;

        // Oil a time skip burned that the save's tender had not yet given, firebox kg, until the feed is there to draw it.
        private float savedOwed;

        private void SettleOwed()
        {
            if (feed == null || !(savedOwed > 0f))
                return;
            feed.Owed = savedOwed;
            savedOwed = 0f;
        }

        /// <summary>The firing valve's stop for the drifting fire, set and taken out by a click on the valve; kept in the save.</summary>
        public FiringValveStop Stop { get; } = new FiringValveStop();

        internal FiringValveGrab ValveGrab { get; } = new FiringValveGrab();

        /// <summary>Only the game simulating this burner changes its saved stop.
        /// Repeating a click made against an older view must not toggle it twice.</summary>
        internal string SetValveStop(float at, bool remote = false)
        {
            var wasIn = Stop.In;
            // A guest's click may arrive after the driver has shut the valve.
            // Never reopen it on the strength of an old setting. A release is always safe.
            if (remote && !wasIn && at >= FiringValveStop.LeastStop)
            {
                var opening = Feed?.ControlPort?.Value ?? 0f;
                if (opening < FiringValveStop.LeastStop || !(Mathf.Abs(opening - at) < 0.02f))
                    return "Firing valve moved. Click again to set the stop.";
                at = opening;
            }
            if (wasIn != (at >= FiringValveStop.LeastStop))
                Stop.Toggle(at);
            if (Stop.In)
                return $"Firing valve stop set at {Stop.At:P0}: the valve won't close past it. Click the valve again to take it out";
            return wasIn
                ? "Firing valve stop out: the valve closes all the way"
                : "Open the firing valve to where the stop should go, then click it";
        }

        /// <summary>A flareback's cloud at the stack, 0 to 1.</summary>
        public float FlarebackSmoke { get; private set; }

        /// <summary>Shows the host's flareback cloud, on a multiplayer client.</summary>
        public void MirrorFlarebackSmoke(float smoke) => FlarebackSmoke = smoke;

        /// <summary>
        /// How dark the stack is, 0 clear to 1 black: the fire's smoke, or a
        /// sand burst's or flareback's black cloud. The smoke density readout
        /// and the stack's look both take it.
        /// </summary>
        public float StackDarkness => Mathf.Clamp01(Mathf.Max(Model.StackSmoke, 3f * Mathf.Max(Model.SandBurst, FlarebackSmoke)));

        /// <summary>The flareback on the last tick, 0 none to 1 the worst; the effects take it.</summary>
        public float PendingFlareback { get; set; }

        /// <summary>
        /// The fire door's opening, 0 to 1, as its air reaches the fire. A stock engine
        /// converted to oil has its fire door blanked (S282OilCab): its only
        /// opening is the peephole, whose bore is this share of the stock door's.
        /// </summary>
        public float DoorOpening => blankedDoor ? PeepHole * peepHoleShare : doorPort != null ? Mathf.Clamp01(doorPort.Value) : 0f;

        /// <summary>The peephole's 84 mm bore against the stock S282's fire door, 0.57 by 0.49 m.</summary>
        internal const float PeepHoleShare = 0.02f;

        /// <summary>How far the way in is open for what is thrown in (waste, sand): the fire door, or on a blanked door the peephole.</summary>
        public float DoorwayOpening => blankedDoor ? PeepHole : DoorOpening;

        private readonly float peepHoleShare;
        private readonly bool blankedDoor;

        public float AtomizerValve => atomizerPort != null ? Mathf.Clamp01(atomizerPort.Value) : OilBurnerFit.Atomizer.Default;

        public float HeaterValve => heaterPort != null ? Mathf.Clamp01(heaterPort.Value) : 0f;

        /// <summary>The cab's shop steam valve, 0 shut to 1 wide open; 0 without one. The shed's steam comes by a stand's line, not by it.</summary>
        public float ShopSteamValve => shopSteamPort != null ? Mathf.Clamp01(shopSteamPort.Value) : 0f;

        /// <summary>Whether a shed stand's blower line reaches the engine's connection: there the shed's steam comes by it alone (checked once a second).</summary>
        public bool StandReaches => standReaches;
        private bool standReaches;

        /// <summary>The boiler's pressure, absolute bar.</summary>
        internal float BoilerPressure => boilerPressure.Value;

 public float SteamLineOpening => HouseLine;

        /// <summary>How far a roundhouse stand's valve is open to the burner through its blower line, 0 without one in.</summary>
        public float HouseLine => HouseLineOf(Car, exhaustSim);

        // The steam the line brings the burner's valves, absolute bar; 0 with none.
        private float LinePressure
        {
            get
            {
                var opening = SteamLineOpening;
                return opening > 0f ? 1f + (SteamLinePressure - 1f) * opening : 0f;
            }
        }

        /// <summary>Air drawn through the firebox, in kg/s.</summary>
        public float AirFlowIn => airFlow.Value;

        /// <summary>Every oil burner's firebox, by car.</summary>
        public static IEnumerable<RealisticOilFirebox> All => ByCar.Where(pair => pair.Key != null).Select(pair => pair.Value).ToList();

        /// <summary>
        /// Every oil firebox walked in place, without a copy, for a walk each
        /// frame (<see cref="All"/>'s copy was garbage every frame): its car
        /// may be gone (Unity's null), and the walk must not add one.
        /// </summary>
        public static Dictionary<TrainCar, RealisticOilFirebox>.ValueCollection InPlace => ByCar.Values;

        public static bool TryGet(TrainCar car, out RealisticOilFirebox firebox)
        {
            firebox = null;
            return car != null && ByCar.TryGetValue(car, out firebox);
        }

        /// <summary>
        /// The oil firebox the player tends from <paramref name="car"/>: its
        /// own, or a coupled loco's, the one the player was last in between
        /// two.
        /// </summary>
        public static bool TryGetTended(TrainCar car, out RealisticOilFirebox firebox) =>
            TryGet(CarCouplings.Tended(car, ByCar), out firebox);

        /// <summary>How hard the draft pulls through the firebox, 0 still to 1 the stock fire's full air.</summary>
        public float Drawing => Mathf.Clamp01(airFlow.Value / Mathf.Max(0.1f, Model.Parameters.MaxCombustionRate * FireModel.AirPerCoal));

        /// <summary>Sand thrown in on the last delivery, in kg, for the log and effects.</summary>
        public float LastSand { get; private set; }

        // A shovelful through the door: coal (from another loco's pile, another
        // mod) has nowhere to go in an oil firebox and is lost. Flue sand goes
        // in by the sand scoop (Items.SandScoopUse), not the shovel.
        private void OnShovelDelivered(float delivered)
        {
            if (delivered != 0f)
                coalControlExtIn.Value = 0f;
        }

        /// <summary>On a multiplayer client: a shovel's load thrown in, which an oil fire loses.</summary>
        public void DeliverFromClient(float pileMass)
        {
        }

        /// <summary>Throws <paramref name="sand"/> kg of the loco's sand into the firebox, through the host in multiplayer.</summary>
        public void ThrowSand(float sand)
        {
            if (Net.TrySend(Car, FireAction.Sand, value: sand))
                return;
            var before = Model.FlueSoot;
            Model.ThrowSand(sand, Drawing);
            LastSand = sand;
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod?.Logger.Log($"{Car?.ID}: {sand:F1} kg of sand thrown in under {Drawing:P0} of the full pull: flue soot {before:P0} -> {Model.FlueSoot:P0}");
#endif
        }

        /// <summary>Gives the firebox its cab ports, once the sim graph is built.</summary>
        public void AttachPorts(Port door, Port atomizer, Port heater, Port shopSteam = null, Port peepHole = null)
        {
            doorPort = door;
            atomizerPort = atomizer;
            heaterPort = heater;
            shopSteamPort = shopSteam;
            peepHolePort = peepHole;
        }

        /// <summary>The fire door's peep hole cover, 0 shut to 1 open; 0 without one.</summary>
        public float PeepHole => peepHolePort != null ? Mathf.Clamp01(peepHolePort.Value) : 0f;

        public override void InitializationAfterConnecting()
        {
            if (boilerBrokenState.IsConnected)
                ReferencedPort(boilerBrokenState).ValueUpdatedInternally += broken =>
                {
                    if (broken == 1f)
                        Model.Extinguish();
                };
        }

        /// <summary>Puts the heat port at nothing, for a tick that failed (<see cref="Patches.TickGuard"/>).</summary>
        internal void NoHeat() => heatReadOut.Value = 0f;

        public override void Tick(float delta)
        {
            if (Order.InCharge)
            {
                // The crew have already accounted for steam in the boiler.
                // A forwarded tender port still needs its draw, including
                // zero on the following tick, even while the crew hold steam.
                Feed?.Draw(0f, 0f, delta);
                return;
            }
            if (!found)
                FindParts();
            // Whether a stand's line reaches, for the lighting steps, looked for once a second.
            standCheck -= delta;
            if (standCheck <= 0f)
            {
                standCheck = 1f;
                standReaches = StandReachesOf(Car);
            }
            // On a game following the loco another simulates; its ports carry that game's values.
            if (Net.Follows(Car))
            {
                Model.SetSteamLine(LinePressure, boilerPressure.Value);
                return;
            }
            if (!resolved)
                Resolve();
            if (Model.FireOn || extinguishExtIn.Value == 1f || Order.Duty == WatchDuty.Leave || boilerPressure.Value <= 1f)
                BetweenFirings = false;
            if (ignitionExtIn.Value == 1f)
            {
                ignitionExtIn.Value = 0f;
            }
            else if (extinguishExtIn.Value == 1f)
            {
                Model.Extinguish();
                extinguishExtIn.Value = 0f;
            }

            var maxFlow = engine != null ? engine.maxFlowReadOut.Value : 0f;
            var exhaust = engine != null && maxFlow > 0f ? Mathf.Clamp01(engine.exhaustFlowReadOut.Value / maxFlow) : 0f;
            var drawn = Model.Step(delta, new OilFireInputs
            {
                FiringValve = Feed != null ? Feed.FiringValve : 0f,
                Atomizer = AtomizerValve,
                Heater = HeaterValve,
                AirFlow = airFlow.Value,
                DoorOpening = DoorOpening,
                Exhaust = exhaust,
                BoilerPressure = boilerPressure.Value,
                BoilerTemperature = boilerTemperature.Value,
                AirTemperature = Ambient.TenderOil,
                TenderFuel = Feed != null ? Feed.TenderFuel : 0f,
                IntakeWater = intakeWaterContent.Value,
                StartupMultiplier = StartupMultiplier(),
                SteamLinePressure = LinePressure,
            });
            // On the shed's line, the burner's steam is not the boiler's.
            Feed?.Draw(drawn, Model.OnSteamLine ? 0f : Model.AtomizerSteam + Model.HeaterSteamUsed, delta);
            if (Model.Flareback > 0f)
            {
                PendingFlareback = Mathf.Max(PendingFlareback, Model.Flareback);
                Main.Mod?.Logger.Log($"{Car?.ID}: oil fire flared back ({Model.Flareback:P0}): lit into gathered vapor and pooled oil");
            }
            // Not while a paid engine's standing costs are held (Patches.ServiceGrace).
            if (drawn > 0f && !Patches.ServiceGrace.Holds(Car))
                coalEnvDamage.Value += drawn;

            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            heatReadOut.Value = Model.Heat;
            // The stock smoke shows the oil's black smoke, a sanding's cloud, and a flareback's.
            FlarebackSmoke *= Mathf.Exp(-delta / FlarebackSmokeTime);
            if (Model.Flareback > 0f)
                FlarebackSmoke = Mathf.Max(FlarebackSmoke, Model.Flareback);
            // The cab's own smoke shades from white to black by this port, and
            // puffs thick black from 0.3 (the 2901's color readers): the
            // stack's darkness, not the stock's six times the unburned share.
            smokeDensityReadOut.Value = StackDarkness;
            SmokeFees.Tick(delta, coalEnvDamage, Car, SmokeNuisance.OilSmoke(Model), Model.FireOn && Model.BurnRate > 0f,
                boilerPressure.Value < startupMaxPressure && Mathf.Abs(forwardSpeed.Value) < 1f);
            Fees.Tick(delta);
            Run.Tick(Car, delta, Model.FireOn, forwardSpeed.Value, drawn, SmokeNuisance.OilSmoke(Model), Model.Parameters.MaxCombustionRate);
            combustionRateNormalizedReadOut.Value = Model.CombustionRateNormalized;
            temperatureReadOut.Value = Model.Temperature;
            oxygenAvailabilityReadOut.Value = Model.FireOn ? Mathf.Clamp01(Model.ExcessAir / OilFire.BestExcessAir) : 1f;
            // The firepan holds no fuel bed; oil pooled in it is what lies there.
            coalLevelReadOut.Value = Model.PooledOil;
            coalLevelNormalizedReadOut.Value = Model.PooledOil / Model.Parameters.MaxCoalCapacity;
            Fireman?.Step(delta);
        }

        /// <summary>
        /// Leaves the fire standing over a clock skip of <paramref name="seconds"/>
        /// (<see cref="StandingEngines"/>). An oil burner has no bed to bank:
        /// sleeping shuts it off, as the game's power off does (the coal fire's
        /// takes that back), and the engine cools. Fast travel leaves it burning
        /// as it was, on the tender's oil. A fire that is out leaves its firing
        /// valve shut, so no oil gathers in the pan to flare back. A watchman
        /// spot-fires when pressure falls, using the same burner and feed.
        /// </summary>
        internal bool StandThroughSkip(float seconds, BoilerWaterRig water, System.Func<float, StandingDraft> draft, out StandingResult result, EngineWatch watch = null)
        {
            result = default;
            if (!water.CanStandThroughSkip)
                return false;
            var shutOff = KeepFire();
            if (shutOff)
                Model.Extinguish();
            var tender = Feed != null ? Feed.TenderFuel : 0f;
            var drawn = 0f;
            if (!water.StandThroughSkip(new StandingConditions { Watch = watch, Draft = draft, Door = DoorOpening },
                    (boiler, steel, left) => StandingEngine.Stand(seconds, Model, () => new OilFireInputs
                    {
                        FiringValve = Feed != null ? Feed.FiringValve : 0f,
                        Atomizer = AtomizerValve,
                        Heater = HeaterValve,
                        AirTemperature = Ambient.TenderOil,
                        TenderFuel = tender - drawn,
                        IntakeWater = intakeWaterContent.Value,
                        SteamLinePressure = LinePressure,
                    }, oil => drawn += oil, steel, boiler, left), out result))
                return false;
            BetweenFirings = !Model.FireOn && (watch != null || BetweenFirings) && Order.Duty != WatchDuty.Leave
                && result.Fire != StandingFire.LowWater && tender > drawn && water.BoilerPressure > 1f;
            if (BetweenFirings || shutOff && watch == null)
                result.Fire = StandingFire.ShutOff;
            if (watch != null)
            {
                Feed?.Shut();
                if (Model.FireOn) Feed?.ControlPort?.ExternalValueUpdate(watch.Valve);
                AtomizerPort?.ExternalValueUpdate(Model.FireOn ? watch.Atomizer : 0f);
                HeaterPort?.ExternalValueUpdate(watch.Heater);
            }
            else if (!Model.FireOn)
                Feed?.Shut();
            Feed?.Owe(drawn);
            if (drawn > 0f && !Patches.ServiceGrace.Holds(Car))
                coalEnvDamage.Value += drawn;
            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            heatReadOut.Value = Model.Heat;
            smokeDensityReadOut.Value = StackDarkness;
            combustionRateNormalizedReadOut.Value = Model.CombustionRateNormalized;
            temperatureReadOut.Value = Model.Temperature;
            coalLevelReadOut.Value = Model.PooledOil;
            coalLevelNormalizedReadOut.Value = Model.PooledOil / Model.Parameters.MaxCoalCapacity;
            return true;
        }

        /// <summary>The automatic fireman on this loco, once its cab is set up.</summary>
        internal FiremanRig Fireman { get; set; }

        /// <summary>The fireman's orders in the save, for a fireman not yet set up when it loaded.</summary>
        internal FiremanSave SavedFireman { get; private set; }
        internal FiremanMode SavedFiremanMode => SavedFireman.Mode;

        /// <summary>The atomizer's and oil heater's cab ports, for the fireman's hands.</summary>
        internal Port AtomizerPort => atomizerPort;
        internal Port HeaterPort => heaterPort;

        /// <summary>Readies the fire as the game's start-up does: lit, the brick hot, the oil warm.</summary>
        public void PrepareFire()
        {
            if (intakeWaterContent.Value <= 0.5f)
                Model.PrepareFire();
            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
        }

        /// <summary>The game's steam-raising speedup now, as the coal fire takes it.</summary>
        public float StartupBoost => StartupMultiplier();

        // The stock steam-raising speedup, as the coal fire takes it.
        private float StartupMultiplier()
        {
            var pressure = Mathf.InverseLerp(startupMaxPressure, 1f, boilerPressure.Value);
            var standing = Mathf.InverseLerp(1f, 0f, Mathf.Abs(forwardSpeed.Value));
            var parameter = gameParams != null && gameParams.SteamStartupMultiplier > 0f ? gameParams.SteamStartupMultiplier : 1f;
            return Mathf.Lerp(1f, StartupMultiplierBase / parameter, pressure * standing);
        }

        // The engine's parts, found on the first tick, on a multiplayer client too.
        private void FindParts()
        {
            found = true;
            engine = FlowOf(Car)?.OrderedSimComps.OfType<ReciprocatingSteamEngine>().FirstOrDefault();
            exhaustSim = ExhaustOf(Car);
        }

        private void Resolve()
        {
            resolved = true;
            // A loco spawned cold has cold oil and brick.
            if (!restored && !Model.FireOn && boilerPressure.Value < 2f)
                Model.Restore(false, Mathf.Max(OilFire.ColdBrick, boilerTemperature.Value), Ambient.TenderOil, Model.FlueSoot);
            Main.Mod?.Logger.Log($"{Car?.ID}: realistic oil burner '{id}': up to {Model.MaxFeed:F2} kg/s of oil (firebox kg), " +
                                 $"firing valve from {(Feed != null ? $"'{Feed.ControlName}'" : "nothing: no feed found")}, " +
                                 $"atomizer {(atomizerPort != null ? "from its cab valve" : "fixed")}, heater {(heaterPort != null ? "from its cab valve" : "off")}, " +
                                 $"fire door {(doorPort != null ? "found" : "not found")}");
        }

        public override JObject GetSaveStateData()
        {
            var data = new JObject();
            SmokeFees.Save(data);
            Fees.Save(data);
            Run.Save(data);
            Order.Save(data);
            if (BetweenFirings) data[SpotKey] = true;
            if (Model.FireOn)
                data.SetBool(RealisticFirebox.FireOnSaveKey, true);
            data.SetFloat(RealisticFirebox.CoalMassSaveKey, Model.PooledOil);
            var envDamage = coalEnvDamage.Value;
            if (envDamage > 0f)
                data.SetFloat(RealisticFirebox.CoalEnvDamageSaveKey, envDamage);
            data.SetFloat(BrickSaveKey, Model.BrickTemperature);
            data.SetFloat(OilTemperatureSaveKey, Model.OilTemperature);
            data.SetFloat(FlueSootSaveKey, Model.FlueSoot);
            if (Model.Vapor > 0f)
                data.SetFloat(VaporSaveKey, Model.Vapor);
            if (Stop.In)
                data.SetFloat(ValveStopSaveKey, Stop.At);
            var owed = savedOwed + (Feed?.Owed ?? 0f);
            if (owed > 0f)
                data.SetFloat(OwedSaveKey, owed);
            (Fireman?.Save() ?? SavedFireman).Write(data);
            return data;
        }

        // The pooled oil and coal share a save key. A return to coal must never
        // turn the pool into a lit bed. Keep the engine's fees and crew settings.
        internal static JObject ReturnToCoal(JObject oil)
        {
            var cold = (JObject)oil.DeepClone();
            foreach (var key in new[] { RealisticFirebox.FireOnSaveKey, BrickSaveKey, OilTemperatureSaveKey, SpotKey,
                                       FlueSootSaveKey, VaporSaveKey, ValveStopSaveKey, OwedSaveKey })
                cold.Remove(key);
            cold.SetFloat(RealisticFirebox.CoalMassSaveKey, 0f);
            return cold;
        }

        internal static bool IsOilSave(JObject data) => data[BrickSaveKey] != null;

        public override void SetSaveStateData(JObject savedData)
        {
            SmokeFees.Restore(savedData);
            Fees.Restore(savedData);
            Run.Restore(savedData);
            Order.Restore(savedData);
            BetweenFirings = savedData?[SpotKey]?.Type == JTokenType.Boolean && (bool)savedData[SpotKey];
            var envDamage = savedData.GetFloat(RealisticFirebox.CoalEnvDamageSaveKey);
            if (envDamage.HasValue)
                coalEnvDamage.Value = envDamage.Value;
            if (StockOilConversion.IsOil(Car) && !IsOilSave(savedData))
            {
                // A stock engine saved burning coal, out of the shops converted: its
                // coal is gone, the fire out, the brick and oil cold. Its saved
                // coal would otherwise lie in the pan as oil, to flare back.
                Model.Restore(false, OilFire.ColdBrick, OilFire.AmbientTemperature, 0f, 0f, 0f);
                restored = true;
                fireOnReadOut.Value = 0f;
                Main.Mod?.Logger.Log($"{Car?.ID}: saved as a coal engine, out of the shops converted to oil: fire out, brick and oil cold");
                return;
            }
            var fireOn = savedData.GetBool(RealisticFirebox.FireOnSaveKey) == true;
            // The stock coal-mass key carries the pooled oil; with the vapor,
            // it keeps the flareback a reload would otherwise clear.
            Model.Restore(fireOn,
                savedData.GetFloat(BrickSaveKey) ?? (fireOn ? OilFire.HotBrick : OilFire.ColdBrick),
                savedData.GetFloat(OilTemperatureSaveKey) ?? OilFire.WarmOil,
                savedData.GetFloat(FlueSootSaveKey) ?? 0f,
                savedData.GetFloat(RealisticFirebox.CoalMassSaveKey) ?? 0f,
                savedData.GetFloat(VaporSaveKey) ?? 0f);
            Stop.Restore(savedData.GetFloat(ValveStopSaveKey) ?? 0f);
            var owed = savedData.GetFloat(OwedSaveKey) ?? 0f;
            savedOwed = owed > 0f && !float.IsInfinity(owed) ? owed : 0f;
            if (Feed != null)
                Feed.Owed = 0f;
            SettleOwed();
            SavedFireman = FiremanSave.Read(savedData);
            Fireman?.Restore(SavedFireman);
            restored = true;
            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
        }
    }
}
