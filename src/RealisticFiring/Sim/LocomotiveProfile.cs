using System.Collections.Generic;
using RealisticChuffs.Core;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>A blower and air pump fit for a locomotive.</summary>
    internal readonly struct BlowerSpec
    {
        public BlowerSpec(float maxBlower, float natural, AirPump pump, int pumps, float mainReservoir = 0f)
        {
            MaxBlower = maxBlower;
            Natural = natural;
            Pump = pump;
            Pumps = pumps;
            MainReservoir = mainReservoir;
        }

        public float MaxBlower { get; }
        public float Natural { get; }
        public AirPump Pump { get; }
        public int Pumps { get; }
        public float MainReservoir { get; }
    }

    /// <summary>A safety valve fit: lift in absolute bar and vent capacity in kg/s.</summary>
    internal readonly struct SafetyValveSpec
    {
        public SafetyValveSpec(float lift, float capacity)
        {
            Lift = lift;
            Capacity = capacity;
        }

        public float Lift { get; }
        public float Capacity { get; }
    }

 internal readonly struct BlowdownSpec
    {
        public BlowdownSpec(float rate, float cabGlassMass)
        {
            Rate = rate;
            CabGlassMass = cabGlassMass;
        }

        public float Rate { get; }
        public float CabGlassMass { get; }
    }

    /// <summary>How an engine's throttle and superheater steam path are laid out.</summary>
    internal enum SteamPathMode
    {
        None,
        Saturated,
        BeforeSuperheater,
        AfterSuperheater,
    }

    /// <summary>Per-locomotive steam path mode and inferred added circuit volume, L.</summary>
    internal readonly struct SteamPathProfile
    {
        public SteamPathProfile(SteamPathMode mode, float pipeVolume = 0f)
        {
            Mode = mode;
            PipeVolume = pipeVolume;
        }

        public static readonly SteamPathProfile Saturated = new SteamPathProfile(SteamPathMode.Saturated);
        public static SteamPathProfile BeforeSuperheater(float pipeVolume) => new SteamPathProfile(SteamPathMode.BeforeSuperheater, pipeVolume);
        public static SteamPathProfile AfterSuperheater(float pipeVolume) => new SteamPathProfile(SteamPathMode.AfterSuperheater, pipeVolume);

        public SteamPathMode Mode { get; }
        public float PipeVolume { get; }
    }

    /// <summary>How an engine carries drifting fittings: none, career upgrades, or prototype equipment.</summary>
    internal readonly struct DriftingProfile
    {
        public static readonly DriftingProfile None = default;
        public static readonly DriftingProfile Upgradable = new DriftingProfile(upgradable: true, snifting: false, valve: false, byPass: false);

        public static DriftingProfile Prototype(bool snifting = false, bool valve = false, bool byPass = false) =>
            new DriftingProfile(upgradable: false, snifting: snifting, valve: valve, byPass: byPass);

        private DriftingProfile(bool upgradable, bool snifting, bool valve, bool byPass)
        {
            IsUpgradable = upgradable;
            PrototypeSnifting = snifting;
            PrototypeValve = valve;
            PrototypeByPass = byPass;
        }

        public bool IsUpgradable { get; }
        public bool PrototypeSnifting { get; }
        public bool PrototypeValve { get; }
        public bool PrototypeByPass { get; }
        public bool HasPrototype => PrototypeSnifting || PrototypeValve || PrototypeByPass;
    }

    /// <summary>How an engine carries an automatic fire door.</summary>
    internal enum AutoFireDoorMode
    {
        None,
        Upgradable,
        Prototype,
    }

    /// <summary>
    /// Cabs with two injector valves feeding the boiler's one injector port
    /// through a calculated average, as CCL cannot wire two: each graph
    /// verified exactly, so no arbitrary calculated or mechanical feed is
    /// taken for cab injectors, and no ports or control save data change.
    /// Right is the first injector, left the second; the adder's inputs
    /// are named as each graph wires them.
    /// </summary>
    internal sealed class TwoValveInjectorGraph
    {
        public string Add, AddA, AddB, Multiplier, MultiplierOut, Factor, FactorPort, Right, Left;
    }

    /// <summary>Per-locomotive injector sizing and valve configuration.</summary>
    internal sealed class InjectorProfile
    {
        /// <summary>Prototype injector delivery at rated pressure, kg/s (US gal/h × 3.785 / 3600).</summary>
        public float? PeriodDelivery { get; set; }

        /// <summary>Whether one cab lever stands for the prototype's two injectors.</summary>
        public bool OneLeverForTwo { get; set; }

        /// <summary>Custom crack opening threshold where a notched cab lever needs it (GWI 2.0.0).</summary>
        public float? CrackOpening { get; set; }

        /// <summary>Verified two-valve averaging graph, where the cab works two injectors through one boiler port.</summary>
        public TwoValveInjectorGraph TwoValveGraph { get; set; }

        /// <summary>Whether this locomotive is fitted with separate injector steam/water valves.</summary>
        public bool HasSteamValves { get; set; }

        /// <summary>Whether the locomotive's injector lifts water rather than being non-lifting.</summary>
        public bool Lifting { get; set; }

        /// <summary>The left injector lifts through a fixed water passage with only a notched steam valve.</summary>
        public bool FixedLiftingLeft { get; set; }

        /// <summary>Whether the cab's own injector levers are the steam valves and the added controls the water regulators.</summary>
        public bool OwnLeverIsSteam { get; set; }

        /// <summary>Keep retired steam control IDs in the sim graph so older saves never route a steam position onto a water valve.</summary>
        public bool KeepLegacySteamControlIds { get; set; }
    }

    /// <summary>Firehole opening geometry in the firing frame, m.</summary>
    internal readonly struct FireholeSeat
    {
        public FireholeSeat(float middle, float foot, float width, float height, float plane)
        {
            Middle = middle;
            Foot = foot;
            Width = width;
            Height = height;
            Plane = plane;
        }

        public float Middle { get; }
        public float Foot { get; }
        public float Width { get; }
        public float Height { get; }
        public float Plane { get; }

        public (float Middle, float Foot, float Width, float Height, float Plane) AsTuple() => (Middle, Foot, Width, Height, Plane);
    }

    /// <summary>A shed hose connection seat in the car frame.</summary>
    internal readonly struct ShedSeat
    {
        public ShedSeat(Vector3 at, float swing = 0f, float down = 0f, float spin = 0f, float @out = 0f)
        {
            At = at;
            Swing = swing;
            Down = down;
            Spin = spin;
            Out = @out;
        }

        public Vector3 At { get; }
        public float Swing { get; }
        public float Down { get; }
        public float Spin { get; }
        public float Out { get; }

        public (Vector3 At, float Swing, float Down, float Spin, float Out) AsTuple() => (At, Swing, Down, Spin, Out);
    }

    /// <summary>Shed blower and water hose connections and hints for a locomotive.</summary>
    internal sealed class ShedProfile
    {
        public bool HasBlowerConnection { get; set; } = true;
        public bool HasWaterConnection { get; set; } = true;
        public bool BlowerRightSide { get; set; }
        public ShedSeat? BlowerSeat { get; set; }
        public ShedSeat? BlowerSeatOverSecondPump { get; set; }
        public ShedSeat? WaterSeat { get; set; }
        public string NativeWaterFittingPath { get; set; }
        public string BlowerHint { get; set; }
        public string WaterHint { get; set; }
    }

    /// <summary>A brick arch's shape in the car frame, m and degrees.</summary>
    internal readonly struct BrickArchShape
    {
        public BrickArchShape(float footAlong, float footUp, float lipAlong, float slope, int tubes)
        {
            FootAlong = footAlong;
            FootUp = footUp;
            LipAlong = lipAlong;
            Slope = slope;
            Tubes = tubes;
        }

        public float FootAlong { get; }
        public float FootUp { get; }
        public float LipAlong { get; }
        public float Slope { get; }
        public int Tubes { get; }
    }

    /// <summary>Compact cab dimensions and fitting overrides for smaller cabs.</summary>
    internal readonly struct CompactCabSpec
    {
        public CompactCabSpec(float deck, float sideFrame, bool waterBase = false, bool narrowAshpanTarget = false)
        {
            Deck = deck;
            SideFrame = sideFrame;
            WaterBase = waterBase;
            NarrowAshpanTarget = narrowAshpanTarget;
        }

        public float Deck { get; }
        public float SideFrame { get; }
        public bool WaterBase { get; }
        public bool NarrowAshpanTarget { get; }
    }

    /// <summary>Calibration fix for cab pressure gauges authored with 0 bar minValue on absolute-bar ports.</summary>
    internal readonly struct PressureGaugeFixSpec
    {
        public PressureGaugeFixSpec(float maxAbsBar, bool boiler, bool chest)
        {
            MaxAbsBar = maxAbsBar;
            Boiler = boiler;
            Chest = chest;
        }

        public float MaxAbsBar { get; }
        public bool Boiler { get; }
        public bool Chest { get; }
    }

    /// <summary>Modeled stoker manifold files and cab-specific stoker bank and lever options.</summary>
    internal readonly struct StokerManifoldModelSpec
    {
        public StokerManifoldModelSpec(string file = null, string twoPersonFile = null,
            bool followsNativeMount = false, bool usesModeledLever = false, bool usesQjBank = false)
        {
            File = file;
            TwoPersonFile = twoPersonFile;
            FollowsNativeMount = followsNativeMount;
            UsesModeledLever = usesModeledLever;
            UsesQjBank = usesQjBank;
        }

        public string File { get; }
        public string TwoPersonFile { get; }
        public bool FollowsNativeMount { get; }
        public bool UsesModeledLever { get; }
        public bool UsesQjBank { get; }

        public string FileFor(bool twoPerson) => twoPerson && TwoPersonFile != null ? TwoPersonFile : File;
    }

    /// <summary>Which modeled cab-fitting bundle supplies a locomotive's stand or mount.</summary>
    internal enum FittingModelSource
    {
        None,
        S282,
        SantaFeBr95,
        Qj,
    }

    /// <summary>A modeled cab fitting entry in one of the mod's fitting bundles.</summary>
    internal readonly struct ModeledFitting
    {
        public ModeledFitting(FittingModelSource source, string key, bool useDonorMaterial = false,
            bool usesCarSeat = false, bool honorDevOverride = true)
        {
            Source = source;
            Key = key;
            UseDonorMaterial = useDonorMaterial;
            UsesCarSeat = usesCarSeat;
            HonorDevOverride = honorDevOverride;
        }

        public FittingModelSource Source { get; }
        public string Key { get; }
        public bool UseDonorMaterial { get; }
        public bool UsesCarSeat { get; }
        public bool HonorDevOverride { get; }
    }

    /// <summary>Modeled cab stands, brackets, and mounts assigned to a locomotive.</summary>
    internal sealed class CabFittingModels
    {
        public ModeledFitting? Jets { get; set; }
        public ModeledFitting? Drifting { get; set; }
        public ModeledFitting? Booster { get; set; }
        public ModeledFitting? FeedPump { get; set; }
        public ModeledFitting? FeedPumpTwoPerson { get; set; }
        public ModeledFitting? FeedPumpTwoPersonFloor { get; set; }
        public ModeledFitting? FeedPumpLeverGauge { get; set; }
        public ModeledFitting? DropGrate { get; set; }
        public ModeledFitting? Ashpan { get; set; }
        public ModeledFitting? InjectorSteam { get; set; }
        public ModeledFitting? InjectorWheel { get; set; }
        public ModeledFitting? OilHeader { get; set; }
        public ModeledFitting? FloorLeverPedestal { get; set; }
    }

    /// <summary>Contiguous vertex ranges to remove from one stock mesh when hiding the speedometer.</summary>
    internal readonly struct SpeedometerMeshCut
    {
        public SpeedometerMeshCut(int vertexCount, int expectedRemoved, (int, int)[] ranges, bool closeShelf = false)
        {
            VertexCount = vertexCount;
            ExpectedRemoved = expectedRemoved;
            Ranges = ranges;
            CloseShelf = closeShelf;
        }

        public int VertexCount { get; }
        public int ExpectedRemoved { get; }
        public (int, int)[] Ranges { get; }
        public bool CloseShelf { get; }
    }

    /// <summary>Paths and mesh cut ranges for removing a locomotive's stock cab speedometer when not fitted.</summary>
    internal sealed class SpeedometerCabSpec
    {
        public string CabPath { get; set; }
        public string DialPath { get; set; }
        public string GlassName { get; set; }
        public string NeedleName { get; set; }
        public string LabelPath { get; set; }
        public SpeedometerMeshCut Cab { get; set; }
        public SpeedometerMeshCut Dial { get; set; }
        public SpeedometerMeshCut Glass { get; set; }
    }

    /// <summary>
    /// A firebox's side sheets as drawn, in its mesh's own frame: distance from
    /// the centerline at heights running down from the door sheet to the throat.
    /// </summary>
    internal sealed class FireboxSheets
    {
        public float ZDoor, ZFront;
        public float[] YDoor, YFront, X;
        public float RightWider;

        /// <summary>The sheet's distance from the middle on <paramref name="side"/> (-1 left, +1 right) at a height and place along the car.</summary>
        public float At(float side, float y, float z)
        {
            var t = Mathf.Clamp01((z - ZDoor) / (ZFront - ZDoor));
            var x = X[X.Length - 1];
            if (y <= Mathf.Lerp(YDoor[0], YFront[0], t))
                x = X[0];
            else
            {
                for (var i = 1; i < X.Length; i++)
                {
                    var below = Mathf.Lerp(YDoor[i - 1], YFront[i - 1], t);
                    var above = Mathf.Lerp(YDoor[i], YFront[i], t);
                    if (y <= above)
                    {
                        x = Mathf.Lerp(X[i - 1], X[i], (y - below) / Mathf.Max(1e-4f, above - below));
                        break;
                    }
                }
            }
            return side > 0f ? x + RightWider : x;
        }
    }

    /// <summary>A firebox's over-fire jet tubes: mesh name, side sheets, door sheet Z, bore radius, and jet coordinates.</summary>
    internal sealed class JetTubeLayout
    {
        public string Mesh;
        public FireboxSheets Sheets;
        public float DoorSheet;
        public float Radius;
        // Side (-1 left, +1 right), m from the door sheet, m over the grate.
        public (float Side, float FromDoor, float Over)[] Jets;
    }

    /// <summary>Cab and exterior visual placements for a locomotive.</summary>
    internal sealed class CabProfile
    {
        /// <summary>
        /// The stoker manifold's seat in a cab laid out for two (the S282's two-person cab upgrade), from the same
        /// anchor as <see cref="StokerManifold"/>; null where there is no such layout.
        /// </summary>
        public Visuals.StokerCab.Placement? StokerManifoldTwoPerson { get; set; }

        /// <summary>The stoker's operating lever's move in a cab laid out for two, as <see cref="StokerLeverMove"/>.</summary>
        public Vector3? StokerLeverMoveTwoPerson { get; set; }
        public Vector3? AshpanPull { get; set; }
        public bool AshpanNoHanger { get; set; }

        /// <summary>Measured deck in car coordinates for BorING's modeled fittings.</summary>
        public float? BoringDeckHeight { get; set; }

        public Vector3? DropGrateOffset { get; set; }

        /// <summary>The drop grate lever's seat in a cab laid out for two, as <see cref="DropGrateOffset"/>.</summary>
        public Vector3? DropGrateOffsetTwoPerson { get; set; }

        /// <summary>Offset from the native fire-dump lever to the deck plate's second socket, when the drop grate copies it.</summary>
        public Vector3? DropGrateSocket { get; set; }
        public Visuals.FeedPumpCab.Spot? FeedPumpSpot { get; set; }

        /// <summary>The feed pump's valve and gauge in a cab laid out for two, as <see cref="FeedPumpSpot"/> (valve in the car's frame).</summary>
        public Visuals.FeedPumpCab.Spot? FeedPumpSpotTwoPerson { get; set; }

        /// <summary>Wall-mounted feed pump gauge seat relative to the fireman's handwheel (oil burners).</summary>
        public Vector3? FeedPumpLeverGaugeSeat { get; set; }
        public (Vector3 Move, Vector3 Turns)? InjectorSteamSeat { get; set; }

        /// <summary>Measured steam lever pivot and mounting face in cab coordinates, with the plate relative to the pivot.</summary>
        public (Vector3 Pivot, Vector3 Face, Vector3 Plate)? InjectorSteamMount { get; set; }
        public Vector3? InjectorSteamFixedSeat { get; set; }
        public Vector3? InjectorSteamSideSeat { get; set; }
        public (string Name, float PlateAft)? InjectorDummyWheel { get; set; }
        public (Vector2 Right, Vector2 Left)? InjectorWaterSeats { get; set; }
        public Visuals.CabWaterRegulators.Levers WaterLevers { get; set; }
        public (string Mesh, float RightTurn, float LeftTurn)? WaterRegulatorMesh { get; set; }
        public (string Name, Vector3 Plate)? RightWaterWheel { get; set; }
        public Visuals.StokerCab.Placement? StokerManifold { get; set; }
        public Vector3? StokerLeverMove { get; set; }
        public string StokerAnchorPort { get; set; }
        public string StokerValveCopyPath { get; set; }
        public float? StokerSupplyPipeAt { get; set; }
        public Vector3? QjStokerSeat { get; set; }
        public Vector3? BoosterPlacement { get; set; }
        public Vector3? BoosterCarSeat { get; set; }
        public Visuals.CabValve.Seat? JetsValveSeat { get; set; }
        public bool JetsValveOwnHandle { get; set; }
        public Visuals.CabValve.Seat? DriftingValveSeat { get; set; }
        public bool DriftingValveOwnHandle { get; set; }
        public Vector2? DriftSoundChest { get; set; }
        public BrickArchShape? BrickArch { get; set; }
        public Color? PlainFireboxWallTone { get; set; }

        /// <summary>The coal bed's base over the maker's empty pile, and its depth at an even share of coal, in m.</summary>
        public (float Base, float Depth)? CoalBed { get; set; }

        /// <summary>
        /// The firebox's floor over the maker's empty pile, in m, at the door
        /// and the front, even between, where its mesh can't be read in game.
        /// </summary>
        public (float Door, float Front)? CoalFloor { get; set; }
        public float FireboxLightGain { get; set; } = 1f;
        public Vector3? OilBurnerValveSeat { get; set; }
        public IReadOnlyDictionary<string, string> OilBurnerLooseWheels { get; set; }

        /// <summary>Rim collider offset aft of bounds center and radius, m, for loose oil wheels whose mesh includes the spindle.</summary>
        public (float AftOffset, float Radius)? OilLooseWheelRim { get; set; }

        /// <summary>Tender livery carrying a native flue-sand hatch used instead of a cab sand box.</summary>
        public string TenderFlueSandLivery { get; set; }
        public CompactCabSpec? CompactCab { get; set; }
        public PressureGaugeFixSpec? PressureGaugeFix { get; set; }
        public StokerManifoldModelSpec? StokerModel { get; set; }
        public bool SprayPlateFromFirehole { get; set; }
        public CabFittingModels Fittings { get; set; }
        public SpeedometerCabSpec Speedometer { get; set; }
        public JetTubeLayout JetTubes { get; set; }
    }

    /// <summary>
    /// Authoritative simulation, fitting, shed, and cab specification for one
    /// supported steam locomotive (possibly shared across multiple livery IDs).
    /// </summary>
    internal sealed class LocomotiveProfile
    {
        public string Id { get; set; }

        /// <summary>Short class label shown on UI pages such as the tablet's Upgrades heading.</summary>
        public string ShortName { get; set; }

        /// <summary>Fraction of the stock firehole left open by a fully open oil peephole.</summary>
        public float? OilPeepholeAreaShare { get; set; }
        public string[] Liveries { get; set; }

        /// <summary>Whether the mod replaces this locomotive's coal firebox.</summary>
        public bool CoalFirebox { get; set; }

        /// <summary>Whether the mod fires this listed locomotive as an oil burner.</summary>
        public bool OilFirebox { get; set; }

        /// <summary>Whether the mod can retrofit its own mechanical stoker onto this locomotive.</summary>
        public bool RetrofitStoker { get; set; }

        /// <summary>Whether this locomotive is fired from the front (its firing frame turned half about).</summary>
        public bool ReversedFiringFrame { get; set; }

        /// <summary>Prototype maximum actual evaporation, kg/s, when the boiler is sized to its prototype.</summary>
        public float? PrototypeEvaporation { get; set; }

        /// <summary>
        /// The prototype's cylinders, bore and stroke in m, where known: what the
        /// chuff synthesizer voices (ExhaustSpecs), whatever the game's engine
        /// definition sizes its steam by. Null takes the game's.
        /// </summary>
        public (float Bore, float Stroke)? PrototypeCylinders { get; set; }

        public FireboxCharacters.Firebox Firebox { get; set; }
        public BlowerSpec? Blower { get; set; }
        public SafetyValveSpec? SafetyValve { get; set; }

        /// <summary>The blowdown's full flow in place of the maker's; null keeps the maker's.</summary>
        public BlowdownSpec? Blowdown { get; set; }
        public BoilerWaterRig.Guard LowWaterGuard { get; set; }
        public TryCockRig.Fit? TryCocks { get; set; }

        /// <summary>Whether the cylinders take the stock engine's steam a stroke (boiler balanced for stock steam).</summary>
        public bool TakesStockSteam { get; set; }

        /// <summary>Whether the engine keeps its steam as it was: no superheater and no wet walls.</summary>
        public bool SuperheaterExempt { get; set; }

        /// <summary>Prototype superheater spec; null uses the default Type A.</summary>
        public SuperheaterSpec Superheater { get; set; }

        public SteamPathProfile SteamPath { get; set; }
        public DriftingProfile Drifting { get; set; }
        public AutoFireDoorMode AutoFireDoor { get; set; }
        public BoosterFit.Fit Booster { get; set; }
        public FeedwaterFit.Fit Feedwater { get; set; }

        public InjectorProfile Injector { get; set; } = new InjectorProfile();
        public FireholeSeat? Firehole { get; set; }
        public string NativeFireholeDoorPath { get; set; }
        public bool NarrowFirebox { get; set; }
        public ShedProfile Shed { get; set; } = new ShedProfile();
        public CabProfile Cab { get; set; } = new CabProfile();

        /// <summary>Optional chimney geometry hint (lip height, bore, outside radius) forwarded to Realistic Stack Effects API v3.</summary>
        public RealisticStackEffects.Core.StackGeometryHint? StackGeometry { get; set; }
    }

    /// <summary>Per-tender metadata for tenders with working water valve handles.</summary>
    internal sealed class TenderProfile
    {
        public string[] Liveries { get; set; }
        public bool HasWaterValves { get; set; }
        public string[] WaterValveHandles { get; set; }
        public float WaterValveTravel { get; set; }
    }
}
