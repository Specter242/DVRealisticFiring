using System;
using System.Diagnostics;
using System.Linq;
using DV.JObjectExtstensions;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
#if !PUBLIC_RELEASE
using RealisticFiring.Diagnostics;
#endif
using RealisticStackEffects;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// Drop-in replacement for the stock LocoSim Firebox, driving a
    /// <see cref="FireModel"/>. Keeps the definition's component ID, every
    /// stock port and port reference with its default value, the stock save
    /// keys, the add-and-reset coal delivery port, ignition and extinguish
    /// requests, the boiler-broken shutdown, and the environmental-damage
    /// meter, so the rest of the loco cannot tell the difference.
    /// </summary>
    internal sealed class RealisticFirebox : SimComponent
    {
        public const string FireOnSaveKey = "fireOn";
        public const string CoalMassSaveKey = "coalMass";
        public const string CoalEnvDamageSaveKey = "coalEnvDmg";
        public const string ZonesSaveKey = "rfZones";
        public const string AshpanSaveKey = "rfAshpan";
        public const string FiremanSaveKey = "rfFireman";

        private const float StartupMultiplierBase = 25f;

        // Clicking to throw ends the hover, and the throw animation takes
        // under a second before the coal arrives.
        internal const float AimHoldTime = 3f;

        // Below this the door counts as shut; the leak path stays open anyway.
        private const float DoorOpenThreshold = 0.05f;

        // A stoker feeds a little every tick, far less than any shovelful;
        // deliveries smaller than this are continuous feed, in kg.
        private const float ContinuousFeedPiece = 0.5f;

        private static readonly AccessTools.FieldRef<PortReference, Port> ReferencedPort =
            AccessTools.FieldRefAccess<PortReference, Port>("port");

        private readonly float startupMaxPressure;
        private ShovelDelivery shovel;
        private readonly FireboxDefinition definition;
        private readonly Port coalCapacity;
        private Patches.RearrangedPowerBoost.View boostView;
        private readonly FireDump fireDump = new FireDump();

        private readonly PortReference coalDumpControl;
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
        private readonly Port coalDumpFlowNormalizedReadOut;
        private readonly Port smokeDensityReadOut;
        private readonly Port combustionRateNormalizedReadOut;
        private readonly Port temperatureReadOut;
        private readonly Port oxygenAvailabilityReadOut;

        private Port doorPort;
        private bool reportedBadStartupParameter;

        private bool doorOpen;
        private float doorOpenTime;
        private float doorMaxOpening;
        private float doorMaxAirFlow;
        private float heatAtDoorOpen;
        private float temperatureAtDoorOpen;

        public RealisticFirebox(FireboxDefinition fDef, TrainCar car)
            : base(fDef.ID)
        {
            definition = fDef;
            Car = car;
            Fees = new OwnedEngineFees(car);
            Order = new WatchOrder(car);
            SmokeFees.Fees = Fees;
            startupMaxPressure = fDef.startupMaxPressure;
            Model = new FireModel(new FireboxParameters(
                fDef.maxCoalCapacity,
                fDef.burnTime,
                fDef.efficiencyAtMaxCombustion,
                fDef.coalDumpRate,
                fDef.combustionRateSmoothTime,
                fDef.temperatureSmoothTime));
            shovel = new ShovelDelivery(Model.Parameters);
            Character = FireboxCharacters.For(car);
            Refit();
            Model.GrateSlope = FireboxCharacters.Slope(car,
                car != null && car.carLivery != null && GrateSlopes.TryGetValue(car.carLivery.id, out var slope) ? slope : 0f);
            var livery = car?.carLivery?.id;
            Model.GrateArea = FireboxCharacters.GrateAreaForLivery(livery,
                livery != null && GrateAreas.TryGetValue(livery, out var area) ? area : 0f);

            // Same ports, IDs, and default values as the stock Firebox.
            intakeWaterContent = AddPortReference(fDef.intakeWaterContent);
            coalDumpControl = AddPortReference(fDef.coalDumpControl, 0.5f);
            coalCapacity = AddPort(fDef.coalCapacityReadOut, fDef.maxCoalCapacity);
            coalLevelReadOut = AddPort(fDef.coalLevelReadOut);
            coalLevelNormalizedReadOut = AddPort(fDef.coalLevelNormalizedReadOut);
            coalControlExtIn = AddPort(fDef.coalControlExtIn);
            coalEnvDamage = AddPort(fDef.coalEnvDamage);
            ignitionExtIn = AddPort(fDef.ignitionExtIn);
            extinguishExtIn = AddPort(fDef.extinguishExtIn);
            airFlow = AddPortReference(fDef.airFlow);
            heatReadOut = AddPort(fDef.heatReadOut);
            coalDumpFlowNormalizedReadOut = AddPort(fDef.coalDumpFlowNormalizedReadOut);
            fireOnReadOut = AddPort(fDef.fireOnReadOut);
            smokeDensityReadOut = AddPort(fDef.smokeDensityReadOut);
            combustionRateNormalizedReadOut = AddPort(fDef.combustionRateNormalizedReadOut);
            temperatureReadOut = AddPort(fDef.temperatureReadOut, 100f);
            forwardSpeed = AddPortReference(fDef.forwardSpeed);
            boilerPressure = AddPortReference(fDef.boilerPressure);
            boilerTemperature = AddPortReference(fDef.boilerTemperature, 100f);
            boilerBrokenState = AddPortReference(fDef.boilerBrokenState);
            oxygenAvailabilityReadOut = AddPort(fDef.oxygenAvailabilityReadOut);

            coalControlExtIn.ValueUpdatedInternally += OnCoalDelivered;
        }

        internal Firebox BoostView => boostView ?? (boostView = new Patches.RearrangedPowerBoost.View(this, definition));

        internal void SetCapacity(float capacity)
        {
            if (capacity != Model.Parameters.MaxCoalCapacity)
            {
                Model.SetCapacity(capacity);
                shovel = new ShovelDelivery(Model.Parameters);
            }
            coalCapacity.Value = capacity;
            UpdateCoalLevel();
        }

        public TrainCar Car { get; }

        /// <summary>This loco's own firebox: its grate, its coal, and its stoker's habits.</summary>
        public FireboxCharacters.Firebox Character { get; }

        /// <summary>Whether this box has its brick arch now, where the arch is an upgrade (<see cref="Upgrades.Fittings"/>).</summary>
        public bool ArchFitted { get; private set; } = true;

        private int fittedVersion = -1;
        private string fittedCarGuid;

        // The box's figures with its fittings as they are now: a stock
        // engine's arch bought or not, every other box as it is.
        private void Refit()
        {
            fittedVersion = Upgrades.Fittings.Version;
            fittedCarGuid = Upgrades.Fittings.CarGuidOf(Car);
            ArchFitted = !Character.ArchLength.HasValue || Upgrades.Fittings.HasArch(Car);
            Model.Character = ArchFitted ? Character.Grate : Character.Grate.WithoutArch(Character.ArchLength.Value);
            var jetsWere = JetsFitted;
            JetsFitted = Character.Jets != null && (Character.JetsAsBuilt || Upgrades.Fittings.HasJets(Car));
            Model.Jets = JetsFitted ? Character.Jets : null;
            // The cab's valve comes and goes with the jets.
            if (JetsFitted != jetsWere && Car != null && Car.loadedInterior != null)
                Visuals.JetsCab.Rebuild(Car);
        }

        /// <summary>The visible smoke the fire makes, for the firebox view and the stack.</summary>
        public FireboxSmoke Smoke { get; } = new FireboxSmoke();

        internal SmokeFees SmokeFees { get; } = new SmokeFees();

        /// <summary>The ash dump's and town smoke's fees: on the stock meter, or at the career manager on an owned engine.</summary>
        internal OwnedEngineFees Fees { get; }
        internal WatchOrder Order { get; }

        /// <summary>How the engine was fired on its current or last run.</summary>
        internal EngineRun Run { get; } = new EngineRun(oil: false);

        /// <summary>
        /// Each livery's grate slope, in degrees, as measured from its coal
        /// pile when a cab first loads; later fireboxes of that livery start
        /// with it.
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, float> GrateSlopes =
            new System.Collections.Generic.Dictionary<string, float>();

        /// <summary>Records the grate's measured slope for this firebox and its livery.</summary>
        public void SetGrateSlope(float degrees)
        {
            Model.GrateSlope = FireboxCharacters.Slope(Car, degrees);
            if (Car != null && Car.carLivery != null)
                GrateSlopes[Car.carLivery.id] = degrees;
        }

        /// <summary>
        /// Each livery's physical grate area, in m²: a known prototype area
        /// takes precedence over its coal mesh. Later fireboxes reuse it.
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, float> GrateAreas =
            new System.Collections.Generic.Dictionary<string, float>();

        /// <summary>
        /// Each livery's grate, as a box in the car's frame (from the grate up
        /// to the coal pile's top), measured when a cab first loads. Kept for
        /// the cab where the game puts it: a grate measured in a cab another
        /// mod has moved (Visuals.CabFrame) is kept less that cab's shift.
        /// </summary>
        public static readonly System.Collections.Generic.Dictionary<string, Bounds> GrateBoxes =
            new System.Collections.Generic.Dictionary<string, Bounds>();

        /// <summary>This loco's grate in its car frame, once a cab of its livery has loaded (moved with its cab).</summary>
        public Bounds? GrateBox
        {
            get
            {
                if (Car == null || Car.carLivery == null || !GrateBoxes.TryGetValue(Car.carLivery.id, out var box))
                    return null;
                box.center += Visuals.CabFrame.Shift(Car);
                return box;
            }
        }

        /// <summary>Records where the grate lies in the car, for its livery.</summary>
        public void SetGrateBox(Bounds carFrame)
        {
            if (Car == null || Car.carLivery == null)
                return;
            carFrame.center -= Visuals.CabFrame.Shift(Car);
            GrateBoxes[Car.carLivery.id] = carFrame;
        }

        /// <summary>Accepts a mesh measurement while preserving a known physical grate area.</summary>
        public void SetGrateArea(float squareMetres)
        {
            Model.GrateArea = FireboxCharacters.GrateAreaForLivery(Car?.carLivery?.id, squareMetres);
            if (Car != null && Car.carLivery != null)
                GrateAreas[Car.carLivery.id] = Model.GrateArea;
        }

        public FireModel Model { get; }

        public float AirFlowIn => airFlow.Value;

        public float DoorOpening => doorPort != null ? Mathf.Clamp01(doorPort.Value) : 0f;

        /// <summary>
        /// Steam and water from a melted fusible plug, as intake water, 0 to 1:
        /// over half puts the fire out and keeps it from being lit. Set by the
        /// boiler's water rig.
        /// </summary>
        public float PlugDrowning { get; set; }

        // Water at the grate: the stock water detector's, or a melted plug's.
        private float IntakeWater => Mathf.Max(intakeWaterContent.Value, PlugDrowning);

        public bool HasDoorPort => doorPort != null;

        /// <summary>The door's port where it is a control that can be moved from outside the sim; null otherwise.</summary>
        public Port DoorControlPort => doorPort != null && doorPort.type == PortType.EXTERNAL_IN ? doorPort : null;

        public float StartupMultiplier { get; private set; } = 1f;

        /// <summary>
        /// The load, kg, a shovelful of <paramref name="scoop"/> kg scooped now becomes (<see cref="Settings.StartupShovelBoost"/>):
        /// times the accelerated startup's speedup, up to <see cref="ShovelSize.MostStartupLoad"/>; the scoop with the setting off.
        /// </summary>
        internal float StartupScoop(float scoop) =>
            Main.EffectiveStartupShovelBoost ? ShovelSize.StartupLoad(scoop, StartupMultiplier, Model.Parameters.MaxCoalCapacity) : scoop;

        /// <summary>Coal the last delivery put on the grate, in kg; 0 when none since the fire was laid.</summary>
        public float LastDeliveryMass { get; private set; }

        /// <summary>Where the last delivery was aimed; null when it followed the fire.</summary>
        public DoorAimSample? LastDeliveryAim { get; private set; }

        /// <summary>Where a shovel, the fire iron, or wood or a rag being laid last pointed in this firebox's door.</summary>
        public DoorAimSample? HoverAim { get; private set; }

        private float continuousFeed;

        public override bool HasSaveData => true;

        /// <summary>
        /// Connects the firebox door port that FireboxSimController names, so
        /// door opening can feed air above the fire. Unconnected means closed.
        /// </summary>
        public void AttachDoorPort(Port port) => doorPort = port;

        /// <summary>
        /// The drop grate's cab lever, a saved control the mod adds to each
        /// supported loco: 0 shut, 1 open. Open, whatever lies on the drop
        /// grate's zones falls into the ashpan.
        /// </summary>
        public static readonly StokerJetControls.Valve DropGrateControl = new StokerJetControls.Valve("rfDropGrate", "Drop grate", null, 0f);

        public void AttachDropGratePort(Port port) => dropGratePort = port;

        /// <summary>Current drop grate lever/model opening, 0 closed to 1 open (readable on both host and multiplayer guests).</summary>
        internal float DropGrateOpening => dropGratePort != null ? Mathf.Clamp01(dropGratePort.Value) : Model.DropGrateOpening;

        /// <summary>
        /// The over-fire jets' globe valve in the cab, a saved control the mod
        /// adds to engines whose box can have jets (<see cref="FireboxCharacters.Firebox.Jets"/>):
        /// 0 shut, 1 wide open. It blows only while the jets are fitted.
        /// </summary>
        public static readonly StokerJetControls.Valve JetsControl = new StokerJetControls.Valve("rfOverFireJets", "Over-fire jets", null, 0f);

        public void AttachJetsPort(Port port) => jetsPort = port;

        private Port jetsPort;

        /// <summary>The jets' valve as it stands, 0 to 1; 0 with no valve.</summary>
        public float JetOpening => jetsPort != null ? Mathf.Clamp01(jetsPort.Value) : 0f;

        /// <summary>Whether this box has its over-fire jets now (<see cref="Upgrades.Fittings"/>).</summary>
        public bool JetsFitted { get; private set; }

        /// <summary>
        /// The ashpan's hopper lever, outside the loco, a control the mod adds
        /// to each supported loco: held open (1), the ashes fall out; it is not
        /// saved, as it springs shut when let go.
        /// </summary>
        public static readonly StokerJetControls.Valve AshpanControl = new StokerJetControls.Valve("rfAshpan", "Ashpan hopper", null, 0f);

        public void AttachAshpanPort(Port port) => ashpanPort = port;

        private Port ashpanPort;
        private bool ashpanWasOpen;
        private float ashpanEmptiedBefore;

        private Port dropGratePort;
        private bool dropGrateWasOpen;
        private float dropGrateCoalBefore;
        private float dropGrateAshBefore;
        private float slicedRecentlyFor;

        /// <summary>
        /// Whether an accepted fire-iron slice happened recently while cleaning
        /// was needed (host-authoritative; mirrored to guests via <see cref="ClientMirror"/>).
        /// </summary>
        internal bool SlicedRecently => slicedRecentlyFor > 0f && FiringAdvice.WantsCleaning(Model);

        /// <summary>Applies the host's recent-slice checklist state on a multiplayer guest.</summary>
        internal void MirrorSlicedRecently(bool sliced) =>
            slicedRecentlyFor = sliced ? ChecklistReader.RecentActionWindow : 0f;

        private static readonly Stopwatch CindersTime = Stopwatch.StartNew();

        /// <summary>The clock <see cref="HeardCinders.Gap"/> is measured by, in s; the check's own there.</summary>
        internal static Func<double> CindersClock = () => CindersTime.Elapsed.TotalSeconds;

        /// <summary>On a multiplayer guest, the host's count of shaken cinders as heard, and what the stack has yet to throw; none heard on the host.</summary>
        internal HeardCinders HeardCinders { get; } = new HeardCinders();

        /// <summary>Applies the host's count of cinders shaken up the stack on a multiplayer guest.</summary>
        internal void MirrorShakeCinders(float total)
        {
            if (HeardCinders.Hear(total, CindersClock()))
                Model.MirrorShakeCinders(HeardCinders.Count);
        }

        private void DecayRecentSlice(float delta)
        {
            if (slicedRecentlyFor <= 0f)
                return;
            if (!FiringAdvice.WantsCleaning(Model))
                slicedRecentlyFor = 0f;
            else if (delta > 0f)
                slicedRecentlyFor = Mathf.Max(0f, slicedRecentlyFor - delta);
        }

        public void ShakeGrate(ShakeStroke stroke = ShakeStroke.Shake)
        {
            if (Net.TrySend(Car, stroke == ShakeStroke.Shake ? FireAction.Shake : FireAction.Wiggle))
                return;
            Model.ShakeGrate(stroke);
        }

        /// <summary>Records where the player points into the door; its kind says what it may steer (<see cref="DoorAimRules"/>).</summary>
        public void NoteAim(DoorAimSample aim) => HoverAim = aim;

        /// <summary>Runs the slice bar under <paramref name="zone"/>'s fire, as with the fire iron.</summary>
        public void Slice(GrateZone zone)
        {
            if (Net.TrySend(Car, FireAction.Slice, (int)zone))
                return;
            var before = Model.Zones[(int)zone].Clinker;
            Model.Slice(zone);
            if (GrateLayout.Row(zone) == 0) ClearStokerTable();
            slicedRecentlyFor = FiringAdvice.WantsCleaning(Model) ? ChecklistReader.RecentActionWindow : 0f;
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: sliced {zone}, clinker {before:F2} -> {Model.Zones[(int)zone].Clinker:F2} kg, " +
                                    $"stirred {Model.Zones[(int)zone].Stirred:P0}");
#endif
        }

        /// <summary>Works <paramref name="zone"/> with the fire iron as a hoe toward <paramref name="direction"/>.</summary>
        public void Push(GrateZone zone, GrateDirection direction)
        {
            if (Net.TrySend(Car, FireAction.Push, (int)zone, (int)direction))
                return;
            var before = Model.Zones[(int)zone].Coal;
            var hookedBefore = Model.HookedOut;
            Model.Push(zone, direction);
            if (GrateLayout.Row(zone) == 0) ClearStokerTable();
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: worked {zone} {direction.ToString().ToLowerInvariant()}, coal there {before:F1} -> {Model.Zones[(int)zone].Coal:F1} kg" +
                                    (Model.HookedOut > hookedBefore ? $", {Model.HookedOut - hookedBefore:F2} kg of ash and clinker hooked out" : ""));
#endif
        }

        /// <summary>
        /// Levels the fire around <paramref name="zone"/>, as raked with an
        /// empty shovel through the door.
        /// </summary>
        public void Rake(GrateZone zone)
        {
            if (Net.TrySend(Car, FireAction.Rake, (int)zone))
                return;
            var before = Model.Zones[(int)zone].Coal;
            Model.Rake(zone);
            if (GrateLayout.Row(zone) == 0) ClearStokerTable();
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: raked {zone}, {before:F1} -> {Model.Zones[(int)zone].Coal:F1} kg there");
#endif
        }

        /// <summary>
        /// Readies the fire as the game's loco start-up does: where stock fills
        /// the firebox and lights it, this lays a clean bed burning evenly
        /// across the grate and filling the firebox, as shed staff would have
        /// built it, rather than a box of green coal that smothers the fire.
        /// A flooded firebox gets the coal but stays out, as ignition does.
        /// </summary>
        public void PrepareFire()
        {
            var lit = intakeWaterContent.Value <= 0.5f;
            Model.LayReadyFire(lit);
            slicedRecentlyFor = 0f;
            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            LastDeliveryMass = 0f;
            LastDeliveryAim = null;
            UpdateCoalLevel();
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: start-up laid a {(lit ? "burning" : "flooded, unlit")} fire of {Model.CoalMass:F1} kg");
#endif
        }

        public override void InitializationAfterConnecting()
        {
            // The stock firebox subscribes to the port behind the reference;
            // that field is internal to DV.Simulation.
            if (boilerBrokenState.IsConnected)
                ReferencedPort(boilerBrokenState).ValueUpdatedInternally += OnBoilerBrokenStateChanged;
        }

        private void OnBoilerBrokenStateChanged(float brokenState)
        {
            if (brokenState == 1f)
            {
                Model.Extinguish();
                fireOnReadOut.Value = 0f;
            }
        }

        private void OnCoalDelivered(float coalMassDelta)
        {
            if (coalMassDelta == 0f)
                return;

            if (coalMassDelta > 0f && coalMassDelta < ContinuousFeedPiece)
            {
                // A stoker's trickle: it goes where the fire needs it, leaves
                // the player's shovel aim alone, and is logged as a total.
                continuousFeed += shovel.Deliver(Model, coalMassDelta, null);
            }
            else if (coalMassDelta > 0f)
            {
                var aim = TakeFreshAim();
                DeliverShovelful(coalMassDelta, aim?.Zone, aim);
            }
            else
            {
                Model.RemoveCoal(-coalMassDelta);
            }

            UpdateCoalLevel();
            coalControlExtIn.Value = 0f;
        }

        /// <summary>
        /// A shovelful into the fire, landing around <paramref name="zone"/> or,
        /// unaimed, where the fire needs it: the player's own, or a multiplayer
        /// client's on the host. Returns the coal accepted.
        /// </summary>
        public float DeliverShovelful(float mass, GrateZone? zone, DoorAimSample? aim = null, bool guestHalfRow = false)
        {
            var accepted = shovel.Deliver(Model, mass, zone, aim?.Keypad.HalfRow ?? guestHalfRow);
            LastDeliveryMass = accepted;
            LastDeliveryAim = aim;
            UpdateCoalLevel();
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
            {
                Main.Mod.Logger.Log($"{Car?.ID}: {mass:F2} kg delivered " +
                                    $"({(aim.HasValue ? "aimed at " + aim.Value : zone.HasValue ? "aimed at " + zone.Value : "following the fire")}), " +
                                    $"{accepted:F2} kg accepted, door {DoorOpening:P0}, door air {Model.DoorAirFlow:F2} kg/s");
            }
#endif
            return accepted;
        }

        /// <summary>
        /// On a multiplayer client: a shovelful thrown here goes to the host
        /// with where it was aimed, and lands in this view's fire at once so
        /// firing feels immediate; the host's next update settles it.
        /// </summary>
        public void DeliverFromClient(float mass) => DeliverFromClient(mass, TakeFreshAim());

        internal void DeliverFromClient(float mass, DoorAimSample? aim)
        {
            var halfRow = aim?.Keypad.HalfRow == true;
            LastDeliveryMass = shovel.Deliver(Model, mass, aim?.Zone, halfRow);
            LastDeliveryAim = aim;
            Net.TrySend(Car, FireAction.Shovelful, aim.HasValue ? (int)aim.Value.Zone : -1,
                direction: halfRow ? NetActions.HalfRow : -1, value: mass);
        }

        /// <summary>The last tick's stoker reading, if a stoker feeds this firebox.</summary>
        public StokerFlow? LastStoker { get; internal set; }

        /// <summary>Stoker engine speed at the last tick, as a share of full speed.</summary>
        public float StokerEngineSpeed { get; internal set; }

        /// <summary>The stoker feeding this firebox, once it has run.</summary>
        public Stoker StokerModel { get; private set; }
        internal float StokerTableCoal => StokerModel?.TableCoal ?? LastStoker?.TableCoal ?? 0f;
        internal float StokerTableFill => StokerModel?.TableFill ?? LastStoker?.TableFill ?? 0f;
        internal bool StokerTableLoaded => StokerModel?.TableNeedsClearing ?? LastStoker?.TableNeedsClearing ?? false;

        /// <summary>
        /// Runs <paramref name="stoker"/> for a tick, its jets throwing coal
        /// straight onto this firebox's zones.
        /// </summary>
        internal StokerFlow Stoke(Stoker stoker, StokerInputs inputs, float dt)
        {
            inputs.AirFlow = AirFlowIn;
            var flow = stoker.Step(dt, inputs, Model);
            continuousFeed += flow.Fed;
            LastStoker = flow;
            StokerModel = stoker;
            StokerEngineSpeed = stoker.EngineSpeed;
            UpdateCoalLevel();
            return flow;
        }

        /// <summary>Coal fed continuously (by a stoker) since the last call, in kg.</summary>
        public float TakeContinuousFeed()
        {
            var fed = continuousFeed;
            continuousFeed = 0f;
            return fed;
        }

        /// <summary>No stoker feeds this box now: an S282's not yet bought (<see cref="RealisticStoker.Fitted"/>).</summary>
        internal void Unstoke()
        {
            LastStoker = null;
            StokerModel = null;
            StokerEngineSpeed = 0f;
        }

        /// <summary>The iron or empty shovel knocks fuel off the distributor at the back of the fire.</summary>
        internal float ClearStokerTable()
        {
            if (DoorOpening < .4f || StokerModel == null) return 0f;
            var moved = StokerModel.ClearTable(Model);
            continuousFeed += moved;
            UpdateCoalLevel();
            return moved;
        }

        // Coal from anything but a shovel the player just pointed into this
        // door (the keyboard shovel, a stoker, another mod) goes where the
        // fire needs it: a rake's aim, or wood or a rag being laid, is not a
        // shovel's (DoorAimRules.AimsCoal).
        private DoorAimSample? TakeFreshAim()
        {
            var aim = HoverAim;
            HoverAim = null;
            return aim.HasValue && DoorAimRules.AimsCoal(aim.Value.Kind, aim.Value.AgeAt(Time.time), AimHoldTime) ? aim : null;
        }

        /// <summary>Puts the heat port at nothing, for a tick that failed (<see cref="Patches.TickGuard"/>).</summary>
        internal void NoHeat() => heatReadOut.Value = 0f;

        /// <summary>Refits the firebox when upgrade rules/purchases change or <c>logicCar</c> is assigned after spawn.</summary>
        internal void RefreshFittings()
        {
            if (fittedVersion != Upgrades.Fittings.Version || fittedCarGuid != Upgrades.Fittings.CarGuidOf(Car))
                Refit();
        }

        public override void Tick(float delta)
        {
            if (Order.InCharge)
            {
                // The crew burn the coal; the stack shows it.
                Smoke.Step(delta, Model);
                return;
            }
            RefreshFittings();
            FollowCoal(delta);
            if (Net.Follows(Car))
            {
                // The host's fire runs the speedup; a guest works out the same one (the Multiplayer mod gives it the
                // host's Steam Startup, the boiler's pressure and the engine's speed), for its shovelfuls and its overlay.
                StartupMultiplier = ComputeStartupMultiplier();
                FollowHost(delta);
                return;
            }
#if !PUBLIC_RELEASE
            var start = PerfMeter.Start();
#endif
            Step(delta);
#if !PUBLIC_RELEASE
            PerfMeter.Stop(PerfSection.Firebox, start);
#endif
            Fireman?.Step(delta);
        }

        /// <summary>The automatic fireman on this loco, once its cab is set up.</summary>
        internal FiremanRig Fireman { get; set; }

        /// <summary>The fireman's orders in the save, for a fireman not yet set up when it loaded.</summary>
        internal FiremanSave SavedFireman { get; private set; }
        internal FiremanMode SavedFiremanMode => SavedFireman.Mode;

        // The coal it fires from, looked for again this often, in s (a tender can be coupled or uncoupled).
        private const float CoalLookAgain = 2f;
        private CoalStore coal;
        private float coalLookIn;

        /// <summary>How far a cover over the coal is open, 0 shut to 1; null where it has none.</summary>
        internal float? CoalCoverOpen => coal != null && coal.HasCover ? coal.Open : (float?)null;

        // The coal going on the fire, as wet as the rain has left it (a
        // client follows its own weather, for the overlay).
        private void FollowCoal(float delta)
        {
            coalLookIn -= delta;
            if (coalLookIn <= 0f)
            {
                coal = CoalStore.For(Car);
                coalLookIn = CoalLookAgain;
            }
            // A setting keeps the rain off the coal.
            coal?.Step(delta, Main.Settings.RainWetsCoal ? GameWeather.Wetness : 0f);
            Model.FeedMoisture = coal != null ? coal.Moisture : CoalMoisture.Delivered;
        }

        private void Step(float delta)
        {
            CheckIgnition();
            CoalDump(delta);
            DropGrate(delta);
            AshpanHopper(delta);

            // The test bed's air burns the fire at its working rate, not a cold boiler's start-up speedup.
#if PUBLIC_RELEASE
            StartupMultiplier = ComputeStartupMultiplier();
#else
            StartupMultiplier = Visuals.FireboxTestBed.AirSet ? 1f : ComputeStartupMultiplier();
#endif
            var consumed = Model.Step(delta, new FireInputs
            {
#if PUBLIC_RELEASE
                AirFlow = airFlow.Value,
#else
                AirFlow = Visuals.FireboxTestBed.AirOr(airFlow.Value),
#endif
                IntakeWater = IntakeWater,
                DoorOpening = DoorOpening,
                StartupMultiplier = StartupMultiplier,
                BoilerTemperature = boilerTemperature.Value,
                Speed = Mathf.Abs(forwardSpeed.Value),
                JetOpening = JetOpening,
                BoilerPressure = boilerPressure.Value,
            });
            // Not while a paid engine's standing costs are held (Patches.ServiceGrace).
            if (consumed > 0f && !Patches.ServiceGrace.Holds(Car))
                coalEnvDamage.Value += consumed;
            Smoke.Step(delta, Model);
            SmokeFees.Tick(delta, coalEnvDamage, Car, SmokeNuisance.CoalSmoke(Model), Model.FireOn && Model.ConsumptionRate > 0f,
                boilerPressure.Value < startupMaxPressure && Mathf.Abs(forwardSpeed.Value) < 1f);
            Fees.Tick(delta);
            Run.Tick(Car, delta, Model.FireOn, forwardSpeed.Value, consumed, SmokeNuisance.CoalSmoke(Model), Model.Parameters.MaxCombustionRate);

            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            heatReadOut.Value = Model.Heat;
            smokeDensityReadOut.Value = Model.SmokeDensity;
            combustionRateNormalizedReadOut.Value = Model.CombustionRateNormalized;
            temperatureReadOut.Value = Model.Temperature;
            oxygenAvailabilityReadOut.Value = Model.OxygenAvailability;
            UpdateCoalLevel();
            DecayRecentSlice(delta);
            TrackDoor(delta);
        }

        /// <summary>
        /// Leaves the fire standing over a clock skip of <paramref name="seconds"/>
        /// (<see cref="StandingEngines"/>), the engine's controls as they stand.
        /// Sleeping sets every engine's controls to neutral just before it skips
        /// the clock, the power off among them, which puts a fire out
        /// (<see cref="KeepFire"/>): it is taken back, and the fire burns, or
        /// burns out, by its coal. With no fire the boiler still cools.
        /// </summary>
        internal bool StandThroughSkip(float seconds, BoilerWaterRig water, Func<float, StandingDraft> draft, out StandingResult result, EngineWatch watch = null)
        {
            result = default;
            if (IntakeWater > 0.5f || !water.CanStandThroughSkip)
                return false;
            KeepFire();
            if (!water.StandThroughSkip(new StandingConditions { Watch = watch, Draft = draft, Door = DoorOpening, Jets = JetOpening },
                    (boiler, steel, left) => StandingEngine.Stand(seconds, Model, steel, boiler, left), out result))
                return false;
            if (watch != null && (watch.Banked || watch.RaiseSteam))
            {
                DoorControlPort?.ExternalValueUpdate(0f);
                jetsPort?.ExternalValueUpdate(0f);
            }
            if (result.Burned > 0f && !Patches.ServiceGrace.Holds(Car))
                coalEnvDamage.Value += result.Burned;
            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            heatReadOut.Value = Model.Heat;
            smokeDensityReadOut.Value = Model.SmokeDensity;
            combustionRateNormalizedReadOut.Value = Model.CombustionRateNormalized;
            temperatureReadOut.Value = Model.Temperature;
            oxygenAvailabilityReadOut.Value = Model.OxygenAvailability;
            UpdateCoalLevel();
            return true;
        }

        // Logs each door opening with the fire as it was, and each closing with
        // how long and how far it was open and what it did to heat and temperature.
        private void TrackDoor(float delta)
        {
            var opening = DoorOpening;
            var open = opening > DoorOpenThreshold;
            if (open)
            {
                doorOpenTime += delta;
                doorMaxOpening = Mathf.Max(doorMaxOpening, opening);
                doorMaxAirFlow = Mathf.Max(doorMaxAirFlow, Model.DoorAirFlow);
            }
            if (open == doorOpen)
                return;

            doorOpen = open;
            if (open)
            {
                doorOpenTime = 0f;
                doorMaxOpening = opening;
                doorMaxAirFlow = Model.DoorAirFlow;
                heatAtDoorOpen = Model.Heat;
                temperatureAtDoorOpen = Model.Temperature;
#if !PUBLIC_RELEASE
                if (Main.Settings.LogCoalDeliveries)
                {
                    Main.Mod.Logger.Log($"{Car?.ID}: door opening: heat {Model.Heat / 1e6f:F2} MW, " +
                                        $"temp {Model.Temperature:F0} C, smoke {Model.SmokeDensity:P0}, " +
                                        $"draft {AirFlowIn:F2} kg/s (grate {Model.PrimaryAirFlow:F2}, door {Model.DoorAirFlow:F2})");
                }
#endif
            }
#if !PUBLIC_RELEASE
            else if (Main.Settings.LogCoalDeliveries)
            {
                Main.Mod.Logger.Log($"{Car?.ID}: door closed after {doorOpenTime:F1} s, up to {doorMaxOpening:P0} open " +
                                    $"and {doorMaxAirFlow:F2} kg/s of door air: heat {heatAtDoorOpen / 1e6f:F2} -> {Model.Heat / 1e6f:F2} MW, " +
                                    $"temp {temperatureAtDoorOpen:F0} -> {Model.Temperature:F0} C, smoke {Model.SmokeDensity:P0}, " +
                                    $"smoke burnt {Model.OverFireBurnout:P0}");
            }
#endif
        }

        // Seconds between pinning a client's fire to the host's.
        private const float FollowInterval = 1f;
        private float followDue;

        // On a multiplayer client the host simulates this fire and its ports
        // carry the host's values. The model shadows it for the firebox view
        // and the stack: it steps on the host's draft and door, writes no
        // ports, and is pinned each second to the host's fire and coal.
        private void FollowHost(float delta)
        {
            // The guest's lighter set the ignition request, and the
            // Multiplayer mod sent it to the host as it changed; the host
            // decides what lights. Cleared here as the host's sim clears its
            // own, or a second request would not change it and never be sent.
            if (ignitionExtIn.Value != 0f)
            {
                if (Net.PulsesByRequest && ignitionExtIn.Value == 1f)
                    Net.TrySend(Car, FireAction.Ignite);
                ignitionExtIn.Value = 0f;
            }
            if (!(delta > 0f))
                return;
            var hostFireOn = fireOnReadOut.Value == 1f;
            if (hostFireOn != Model.FireOn)
            {
                if (hostFireOn)
                    Model.Ignite();
                else
                    Model.Extinguish();
            }
            followDue -= delta;
            if (followDue <= 0f)
            {
                followDue = FollowInterval;
                var hostCoal = coalLevelReadOut.Value;
                if (Mathf.Abs(Model.CoalMass - hostCoal) > 0.5f)
                    Model.MatchCoal(hostCoal);
            }
            var dropOpen = DropGrateOpening > 0.05f;
            if (dropOpen && !dropGrateWasOpen)
                ChecklistReader.NoteDropGrate(Car);
            dropGrateWasOpen = dropOpen;
            Model.Step(delta, new FireInputs
            {
                AirFlow = airFlow.Value,
                IntakeWater = IntakeWater,
                DoorOpening = DoorOpening,
                StartupMultiplier = 1f,
                BoilerTemperature = boilerTemperature.Value,
                Speed = Mathf.Abs(forwardSpeed.Value),
                JetOpening = JetOpening,
                BoilerPressure = boilerPressure.Value,
            });
            Smoke.Step(delta, Model);
            DecayRecentSlice(delta);
        }

        /// <summary>
        /// Whether the lighter at the open door lights this fire now: with the
        /// setting on (a guest's host's), laid coal on a dry grate, the fire
        /// out. Otherwise the lighter lights only the rag.
        /// </summary>
        public bool LighterLightsCoal => LighterLighting.LightsCoal(LighterRule.LightsCoal, Model.CoalMass, IntakeWater, Model.FireOn);

        // The stock ignition request (the lighter, the light-fire key, or a
        // guest's lighter through the Multiplayer mod) lights laid coal only
        // with the setting on; otherwise the wood and rag light the fire.
        /// <summary>A lighter at the open door: lights laid coal where the setting allows (<see cref="LighterLightsCoal"/>).</summary>
        internal void IgniteFromRequest()
        {
            if (!LighterLightsCoal)
                return;
            Model.Ignite();
            fireOnReadOut.Value = 1f;
            Main.Mod?.Logger.Log($"{Car?.ID}: the lighter lit {Model.CoalMass:F1} kg of laid coal");
        }

        private void CheckIgnition()
        {
            if (ignitionExtIn.Value == 1f)
            {
                IgniteFromRequest();
                ignitionExtIn.Value = 0f;
            }
            else if (extinguishExtIn.Value == 1f)
            {
                Model.Extinguish();
                fireOnReadOut.Value = 0f;
                extinguishExtIn.Value = 0f;
            }
        }

        // The dump lever doubles as the rocking grate lever: a short rock wiggles
        // the grate, a half stroke shakes it, holding it over dumps at the stock rate. The dump keeps
        // running while ash or clinker is left, since dumping is how a
        // clinkered fire gets cleaned. Each hold dumps at most its DumpStroke's
        // share of the fire, so a lever value stuck over the dump point (a
        // multiplayer desync) cannot empty the grate: only the host's sim
        // dumps, and it counts here.
        private void CoalDump(float delta)
        {
            var dump = fireDump.Step(Model, coalDumpControl.Value, delta);
            for (var i = 0; i < dump.Wiggles + dump.Shakes; i++)
                Shake(i < dump.Wiggles ? ShakeStroke.Wiggle : ShakeStroke.Shake);
            coalDumpFlowNormalizedReadOut.Value = dump.Flow;
#if !PUBLIC_RELEASE
            if (dump.HoldSpent && Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: this hold of the dump lever has dumped its share; {Model.CoalMass:F1} kg of coal left");
#endif
        }

        // The drop grate: whatever lies on it falls while the lever stands open.
        // Logs what went each time it is shut again.
        private void DropGrate(float delta)
        {
            var opening = dropGratePort != null ? Mathf.Clamp01(dropGratePort.Value) : 0f;
            var open = opening > 0.05f;
            if (open && !dropGrateWasOpen)
            {
                dropGrateCoalBefore = Model.CoalDumped;
                dropGrateAshBefore = Model.DroppedAshAndClinker;
                ChecklistReader.NoteDropGrate(Car);
            }
#if !PUBLIC_RELEASE
            else if (!open && dropGrateWasOpen && Main.Settings.LogCoalDeliveries)
            {
                Main.Mod.Logger.Log($"{Car?.ID}: drop grate shut; {Model.DroppedAshAndClinker - dropGrateAshBefore:F1} kg of ash and clinker " +
                                    $"and {Model.CoalDumped - dropGrateCoalBefore:F1} kg of fire went through; clinker left {Model.ClinkerMass:F1} kg");
            }
#endif
            dropGrateWasOpen = open;
            Model.OpenDropGrate(open ? opening : 0f, delta);
        }

        // The ashpan's hopper doors: the ashes fall out while the lever is held.
        // Logs what came out each time it is let go.
        private void AshpanHopper(float delta)
        {
            var opening = ashpanPort != null ? Mathf.Clamp01(ashpanPort.Value) : 0f;
            var open = opening > 0.05f;
            if (open && !ashpanWasOpen)
                ashpanEmptiedBefore = Model.AshpanEmptied;
#if !PUBLIC_RELEASE
            else if (!open && ashpanWasOpen && Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: ashpan hopper shut; {Model.AshpanEmptied - ashpanEmptiedBefore:F0} kg of ashes let out, " +
                                    $"{Model.Ashpan:F0} kg left ({Model.AshpanFill:P0})");
#endif
            ashpanWasOpen = open;
            if (open && Model.Ashpan > 0f)
                EmptyAshpan(opening, delta, Shed.ShedStands.CanDisposeAsh(Car));
        }

        /// <summary>
        /// Emptying outside a servicing track adds the ash actually let out
        /// to the game's coal environmental meter. Its normal debt, payment,
        /// and coalEnvDmg save path then handle the charge. On an owned
        /// engine, whose environmental fee the game ignores, it is owed at the
        /// career manager instead (<see cref="OwnedEngineFees"/>).
        /// </summary>
        internal void EmptyAshpan(float opening, float delta, bool atServiceTrack)
        {
            if (Net.Follows(Car))
                return;
            var emptied = Model.OpenAshpan(opening, delta);
            if (!atServiceTrack && emptied > 0f)
                Fees.AddUnits(PenaltyFee.AshDump, emptied, coalEnvDamage);
        }

        private void Shake(ShakeStroke stroke)
        {
            var ashBefore = Model.AshMass;
            var clinkerBefore = Model.ClinkerMass;
            var droppedBefore = Model.CoalDroppedThroughGrate;
            var cindersBefore = Model.ShakeCinders;
            var drawing = Model.Drawing;
            Model.ShakeGrate(stroke);
#if !PUBLIC_RELEASE
            if (Main.Settings.LogCoalDeliveries)
                Main.Mod.Logger.Log($"{Car?.ID}: grate {(stroke == ShakeStroke.Shake ? "shaken" : "wiggled")} at {drawing:P0} draft, " +
                                    $"ash {ashBefore:F2} -> {Model.AshMass:F2} kg, clinker {clinkerBefore:F2} -> {Model.ClinkerMass:F2} kg, " +
                                    $"{Model.CoalDroppedThroughGrate - droppedBefore:F2} kg of fire into the ashpan, " +
                                    $"{Model.ShakeCinders - cindersBefore:F2} kg up the stack");
#endif
        }

        // Stock fast startup: up to 25× faster combustion while the boiler is
        // below startupMaxPressure and the loco stands still.
        private float ComputeStartupMultiplier()
        {
            var pressure = Mathf.InverseLerp(startupMaxPressure, 1f, boilerPressure.Value);
            var standing = Mathf.InverseLerp(1f, 0f, Mathf.Abs(forwardSpeed.Value));
            var parameter = gameParams != null ? gameParams.SteamStartupMultiplier : 1f;
            if (parameter <= 0f)
            {
                if (!reportedBadStartupParameter)
                {
                    Main.Mod.Logger.Error($"Unexpected SteamStartupMultiplier {parameter}; using 1");
                    reportedBadStartupParameter = true;
                }
                parameter = 1f;
            }
            return Mathf.Lerp(1f, StartupMultiplierBase / parameter, pressure * standing);
        }

        /// <summary>
        /// Lays <paramref name="coal"/> kg evenly over the grate, all of it
        /// burning: the firebox test bed's capture runs (a development tool),
        /// for a working fire on a standing engine.
        /// </summary>
        internal void LayBurningBed(float coal)
        {
            Model.Restore(true, coal);
            slicedRecentlyFor = 0f;
            fireOnReadOut.Value = 1f;
            UpdateCoalLevel();
        }

        private void UpdateCoalLevel()
        {
            var coal = Model.CoalMass;
            coalLevelReadOut.Value = coal;
            coalLevelNormalizedReadOut.Value = coal / Model.Parameters.MaxCoalCapacity;
        }

        public override JObject GetSaveStateData()
        {
            var data = new JObject();
            SmokeFees.Save(data);
            Fees.Save(data);
            Run.Save(data);
            Order.Save(data);
            if (Model.FireOn)
                data.SetBool(FireOnSaveKey, true);
            data.SetFloat(CoalMassSaveKey, Model.CoalMass);
            var envDamage = coalEnvDamage.Value;
            if (envDamage > 0f)
                data.SetFloat(CoalEnvDamageSaveKey, envDamage);
            data[ZonesSaveKey] = new JArray(Model.SaveZones());
            data["rfStarters"] = new JArray(Model.SaveStarters());
            if (Model.Ashpan > 0f)
                data.SetFloat(AshpanSaveKey, Model.Ashpan);
            (Fireman?.Save() ?? SavedFireman).Write(data);
            return data;
        }

        public override void SetSaveStateData(JObject savedData)
        {
            // A pending oil conversion can also be reversed by loading the world.
            if (RealisticOilFirebox.IsOilSave(savedData))
                savedData = RealisticOilFirebox.ReturnToCoal(savedData);
            SmokeFees.Restore(savedData);
            Fees.Restore(savedData);
            Run.Restore(savedData);
            Order.Restore(savedData);
            var fireOn = savedData.GetBool(FireOnSaveKey) == true;
            var coalMass = savedData.GetFloat(CoalMassSaveKey) ?? 0f;

            // Zones written by this mod win when they agree with the stock
            // total; a stock save, or one another tool edited, is spread evenly.
            var zones = ReadZones(savedData);
            var restored = zones != null
                           && Math.Abs(FireModel.SavedCoalMass(zones) - coalMass) < 0.5f
                           && Model.RestoreZones(fireOn, zones);
            if (!restored)
                Model.Restore(fireOn, coalMass);
            Model.RestoreAshpan(savedData.GetFloat(AshpanSaveKey) ?? 0f);
            try { Model.RestoreStarters((savedData["rfStarters"] as JArray)?.Select(t => (float)t).ToArray()); }
            catch (Exception) { Model.RestoreStarters(null); }

            var envDamage = savedData.GetFloat(CoalEnvDamageSaveKey);
            if (envDamage.HasValue)
                coalEnvDamage.Value = envDamage.Value;

            SavedFireman = FiremanSave.Read(savedData);
            Fireman?.Restore(SavedFireman);

            fireOnReadOut.Value = Model.FireOn ? 1f : 0f;
            slicedRecentlyFor = 0f;
            UpdateCoalLevel();
        }

        private static float[] ReadZones(JObject savedData)
        {
            try
            {
                return (savedData[ZonesSaveKey] as JArray)?.Select(token => (float)token).ToArray();
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidCastException || e is FormatException)
            {
                Main.Mod.Logger.Warning($"Ignoring unreadable '{ZonesSaveKey}' save data: {e.Message}");
                return null;
            }
        }
    }
}
