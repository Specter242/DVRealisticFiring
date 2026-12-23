using RealisticFiring.Core;
using RealisticStackEffects;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// An S282-like engine for the fireman to work: the real fire, shovel, and
/// injector, a simple boiler whose pressure follows the heat it gains, a
/// draft from the exhaust and blower, and the water's solids. The engine's
/// steam is scripted.
/// </summary>
internal sealed class Footplate
{
    public const float Dt = 0.05f;

    // Heat to raise the boiler a bar, in J: about 10 t of water at 4 °C a bar.
    private readonly float HeatPerBar;
    private readonly bool saturationCurve;

    // Heat the boiler loses through its lagging, in W per °C over the air's 20.
    private const float LossPerDegree = 1000f;

    // Latent heat at working pressure, in J/kg.
    private const float Latent = 1.95e6f;

    // Draft: air through a still fire, and per kg of exhaust and blower steam, in kg/s.
    private readonly float PassiveAir;
    private const float Entrainment = S282Entrainment;

    /// <summary>Air per kg of exhaust steam, the bench's.</summary>
    public const float S282Entrainment = 3.5f;

    private readonly float BlowerSteam;
    private const float BlowdownRate = 20f;
    private const float FeedPpm = 350f;

    // Water below the crown sheet, and between the crown sheet and the steam outlet, in kg.
    private const float CrownMass = 8000f;
    public const float GlassMass = 4000f;

    /// <summary>The water the cab's glass shows from foot to top, in kg: a short glass shows less.</summary>
    public float GlassHolds = GlassMass;

    private sealed class Steam : ISteamProperties
    {
        public float SteamEnthalpy(float pressure) => 2675f + 9f * (pressure - 1f);
        public float WaterEnthalpy(float temperature) => 4.19f * temperature;
        public float WaterTemperature(float enthalpy) => enthalpy / 4.19f;
        public float SaturationTemperature(float pressure) => 100f + 7f * (pressure - 1f);
    }

    private static readonly Steam Water = new Steam();

    public static FireboxParameters S282 => new FireboxParameters(150f, 120f, 0.5f, 10f, 5f, 15f);

    public Footplate(FiremanMode mode = FiremanMode.Road, float coal = 40f, float pressure = 14.5f, float glass = 0.55f,
        float injectorDelivery = 4f, float stokerFeed = 0f, float pumpFeed = 0f, FootplateEngine? engine = null, FireTuning? tuning = null,
        float secondInjectorDelivery = 0f)
    {
        engine ??= FootplateEngine.S282Like;
        HeatPerBar = engine.HeatPerBar;
        saturationCurve = engine.SaturationCurve;
        PassiveAir = engine.PassiveAir;
        BlowerSteam = engine.BlowerSteam;
        SafetyValve = engine.SafetyValve;
        FullWork = engine.FullWorkSteam;
        if (stokerFeed > 0f)
            Stoker = new Stoker(new StokerSpec(engine.Firebox, stokerFeed) { MeanCoalBetweenJams = 0f }, engine.Firebox, new Random(1));
        if (pumpFeed > 0f)
            Pump = new FeedPump(new FeedPumpSpec(FeedHeaterType.Open, pumpFeed));
        Injector = new Injector(new InjectorSpec(injectorDelivery, Math.Max(15f, SafetyValve)));
        if (secondInjectorDelivery > 0f)
            SecondInjector = new Injector(new InjectorSpec(secondInjectorDelivery, Math.Max(15f, SafetyValve)));
        Fire = FireTestKit.BurningFire(engine.Firebox, coal, tuning ?? FireTestKit.CleanCoal);
        if (engine.Character != null)
            Fire.Character = engine.Character;
        Fire.GrateArea = engine.GrateArea;
        Shovel = new ShovelDelivery(Fire.Parameters);
        Fireman.Mode = mode;
        Pressure = pressure;
        WaterMass = glass * GlassMass;
    }

    private StokerFlow StokerReading()
    {
        StokerFlow flow = default;
        Stoker?.ReadGauges(StokerControls, Pressure, ref flow);
        return flow;
    }

    public FireModel Fire { get; }
    public ShovelDelivery Shovel { get; }
    public Injector Injector { get; }

    /// <summary>The other side's injector, on an engine with two.</summary>
    public Injector? SecondInjector { get; }
    public float SecondInjectorLever;
    public bool InjectorFixedWater;
    public bool SecondInjectorFixedWater;

    /// <summary>A stoker, where fitted (the S282's retrofit feeds 1.56 kg/s).</summary>
    public Stoker? Stoker { get; }

    /// <summary>A feedwater heater and pump, where fitted.</summary>
    public FeedPump? Pump { get; }

    public StokerControls StokerControls;

    /// <summary>The stoker's jets left at the working setting whatever the fireman asks, as on a loco without jet valves.</summary>
    public bool FixedJets;
    public float PumpValve;
    public FeedPumpFlow PumpFlow;
    public float Stoked;
    public AutoFireman Fireman { get; } = new AutoFireman();

    public float Pressure;
    public float SafetyValve;

    /// <summary>Where the boiler would burst; 0, not known.</summary>
    public float BurstPressure;
    public float WaterMass;
    public float TenderWater = 20_000f;
    public float TenderCoal = 10_000f;
    public float Solids = 500f;

    /// <summary>The steam the engine takes at full work, in kg/s (the S282's throttle).</summary>
    public const float FullWorkSteam = 6f;

    /// <summary>This engine's steam at full work, in kg/s (<see cref="FullWorkSteam"/> for the S282-like one).</summary>
    public float FullWork { get; }

    // The engineer's side.
    public float EngineSteam;

    /// <summary>How wrong the fireman's ear is: the work he hears over the work done.</summary>
    public float WorkHeardBias = 1f;

    /// <summary>The glass bobs this much either way (foam, the engine's rocking).</summary>
    public float GlassBob;

    /// <summary>The glass reads this much over the water's level from the engine's tilt now (+ front up), and the most and least on the road ahead.</summary>
    public float Tilt;
    public float TiltHigh;
    public float TiltLow;

    /// <summary>The crown sheet on the glass's scale.</summary>
    public float Crown;


    /// <summary>The hardest work ahead along the road, as a share of full work.</summary>
    public float WorkAhead;
    public float? SteamAhead;
    public bool Standing;
    public bool Braking;

    /// <summary>The game's Steam Startup speedup on the fire (1 none).</summary>
    public float StartupMultiplier = 1f;

    /// <summary>
    /// The game's Steam Startup setting (1 at 100 %, 25 at 2,500 %); when set,
    /// <see cref="StartupMultiplier"/> follows the pressure and standing each
    /// tick as the game computes it: up to 25 over the setting at 1 bar,
    /// none at the firebox's start-up pressure or moving.
    /// </summary>
    public float? SteamStartup;

    /// <summary>The firebox's start-up pressure, absolute bar.</summary>
    public float StartupMaxPressure = 13f;

    /// <summary>Standing with the reverser set and the brakes off.</summary>
    public bool StartComing;

    /// <summary>The engineer's throttle; by default open while the engine draws steam.</summary>
    public float? Throttle;

    // The controls, as the fireman last set them.
    public float Door;

    /// <summary>The over-fire jets' valve, where the box has jets.</summary>
    public float JetValve;
    public float Blower;
    public float Blowdown;

    /// <summary>The mod's own boiler water in place of the bench's plain solids, when set.</summary>
    public BoilerWater? Impurities;
    public float Damper = 1f;
    public float InjectorLever;

    /// <summary>With its own steam valve (the lever then its water valve), where that sits; null for the one lever.</summary>
    public float? InjectorSteam;

    /// <summary>Water run out of the overflow, in kg.</summary>
    public float Overflowed;

    /// <summary>The water as it stands level, in glass shares; the glass reads <see cref="GlassShown"/>.</summary>
    public float Glass => WaterMass / GlassHolds;
    public float GlassShown => Glass + Tilt;
    // The draft as the mod fits it: the blower's steam entrains more air a kg than the exhaust's.
    public SteamDraft Draft => new SteamDraft(BlowerSteam, PassiveAir, Entrainment, SafetyValve);
    public float BlowerFlow => Draft.BlowerSteam(Pressure, Blower);
    public float Air => DraftScale * Draft.Air(EngineSteam + AirPumpSteam + BoosterUpStack, BlowerFlow, Damper);

    /// <summary>The draft as a share of what the fit gives, for an engine that steams poorly (1 as fitted).</summary>
    public float DraftScale = 1f;

    /// <summary>Steam an air pump takes, kg/s, its exhaust up the stack with the engine's.</summary>
    public float AirPumpSteam;

    /// <summary>Steam a booster takes from the boiler, kg/s.</summary>
    public float BoosterSteam;

    /// <summary>Of <see cref="BoosterSteam"/>, what its open cylinder cocks blow at the trailing truck, kg/s.</summary>
    public float BoosterCocks;

    /// <summary>Whether the booster is in gear (its beats among the engine's) or idling.</summary>
    public bool BoosterInGear = true;

    /// <summary>
    /// Since #351, the booster's exhaust leaves by the stack, drawing the
    /// fire, and the fireman hears it; false: as before, a vent of its own
    /// at the trailing truck that he never heard.
    /// </summary>
    public bool BoosterToStack = true;

    /// <summary>Whether the fireman hears the booster (false: as before #351, deaf to it wherever its exhaust goes).</summary>
    public bool BoosterHeard = true;

    private float BoosterUpStack => BoosterToStack ? Math.Max(0f, BoosterSteam - BoosterCocks) : 0f;
    private float BoosterBeats => BoosterHeard && BoosterInGear ? BoosterUpStack : 0f;
    public float Time { get; private set; }

    // What happened.
    public float CoalFired;
    public float CoalBurned;
    public float SteamMade;
    public float BlownOff;
    public readonly List<float> Throws = new List<float>();
    public readonly List<ShakeStroke> Shakes = new List<ShakeStroke>();
    public readonly List<GrateZone> Rakes = new List<GrateZone>();
    public readonly List<FiremanActions> Log = new List<FiremanActions>();
    public bool InjectorBroke;
    public float SecondFed;
    public FiremanActions Last;

    public FiremanReadings Readings => new FiremanReadings
    {
        Pressure = Pressure,
        SafetyValve = SafetyValve,
        BurstPressure = BurstPressure,
        AuxiliarySteam = AirPumpSteam + BlowerFlow,
        BoosterSteam = BoosterHeard && BoosterToStack ? BoosterSteam - BoosterBeats : 0f,
        Standing = Standing,
        Braking = Braking,
        Throttle = Throttle ?? (EngineSteam > 0.05f ? 0.6f : 0f),
        Cutoff = StartComing || !Standing && EngineSteam > 0.05f ? 0.6f : 0f,
        RoadKnown = SteamAhead.HasValue,
        WorkSoon = (SteamAhead ?? 0f) / FullWork,
        Glass = GlassShown + GlassBob * MathF.Sin(2f * MathF.PI * 1.3f * Time),
        GlassTilt = Tilt,
        GlassTiltHigh = TiltHigh,
        GlassTiltLow = TiltLow,
        Work = (WorkHeardBias * EngineSteam + BoosterBeats) / FullWork,
        WorkAhead = WorkAhead,
        FullWorkSteam = FullWork,
        GlassMass = GlassHolds,
        Crown = Crown,
        InjectorLeast = Injector.Spec.LeastShare(Pressure),
        TenderWater = TenderWater,
        TenderCoal = TenderCoal,
        Injector = Injector.State,
        InjectorLever = InjectorLever,
        InjectorFixedWater = InjectorFixedWater,
        InjectorSteamValve = InjectorSteam.HasValue,
        InjectorSteam = InjectorSteam ?? 0f,
        InjectorCrack = Injector.Spec.CrackOpening,
        InjectorStartPressure = Injector.Spec.StartPressure,
        InjectorFullFeed = Injector.FullDelivery(Pressure),
        HasSecondInjector = SecondInjector != null,
        SecondInjector = SecondInjector?.State ?? InjectorState.Off,
        SecondInjectorLever = SecondInjectorLever,
        SecondInjectorFixedWater = SecondInjectorFixedWater,
        HasStoker = Stoker != null,
        StokerJammed = Stoker != null && Stoker.Jammed,
        StokerTableLoaded = Stoker?.TableNeedsClearing ?? false,
        StokerThrottle = StokerControls.Throttle,
        StokerEngineSpeed = Stoker?.EngineSpeed ?? 0f,
        StokerWorkingPressure = Stoker?.Spec.EngineWorkingPressure ?? 0f,
        StokerEnginePressure = StokerReading().EnginePressure,
        StokerRunningForward = StokerControls.Direction == StokerDirection.Forward,
        StokerFullFeed = Stoker != null ? Stoker.Spec.MaxFeedRate : 0f,
        HasPump = Pump != null,
        Pump = PumpFlow.State,
        PumpFullFeed = Pump != null ? Pump.Spec.Capacity : 0f,
        Solids = Solids,
        ShovelMass = 3f,
        StartupMultiplier = StartupMultiplier,
    };

    /// <summary>Runs for <paramref name="seconds"/>, calling <paramref name="each"/> after every tick.</summary>
    public void Run(float seconds, Action<Footplate>? each = null)
    {
        for (var t = 0f; t < seconds - 1e-4f; t += Dt)
        {
            Tick();
            each?.Invoke(this);
        }
    }

    private void Tick()
    {
        Time += Dt;
        if (SteamStartup is float setting)
        {
            var t = Math.Clamp((StartupMaxPressure - Pressure) / (StartupMaxPressure - 1f), 0f, 1f) * (Standing ? 1f : 0f);
            StartupMultiplier = 1f + (25f / setting - 1f) * t;
        }
        var actions = Fireman.Step(Dt, Fire, Readings);
        Last = actions;
        if (Fireman.Mode != FiremanMode.Off)
        {
            if (actions.Shovelful > 0f)
            {
                CoalFired += Shovel.Deliver(Fire, actions.Shovelful, actions.Aim);
                TenderCoal -= actions.Shovelful;
                Throws.Add(Time);
            }
            if (actions.Shake.HasValue)
            {
                Fire.ShakeGrate(actions.Shake.Value);
                Shakes.Add(actions.Shake.Value);
            }
            if (actions.Rake.HasValue)
            {
                Fire.Rake(actions.Rake.Value);
                Rakes.Add(actions.Rake.Value);
            }
            Door = actions.Door;
            JetValve = actions.OverFireJets;
            Blower = actions.Blower;
            Blowdown = actions.Blowdown;
            Damper = actions.Damper;
            InjectorLever = actions.Injector;
            SecondInjectorLever = actions.SecondInjector;
            if (InjectorSteam.HasValue)
                InjectorSteam = actions.InjectorSteam;
            PumpValve = actions.Pump;
            StokerControls = actions.StokerSettings;
            if (FixedJets)
            {
                var working = StokerControls.Working(actions.StokerThrottle);
                working.Direction = actions.StokerDirection;
                StokerControls = working;
            }
        }

        var stokerSteam = 0f;
        if (Stoker != null)
        {
            var stoked = Stoker.Step(Dt, new StokerInputs { Controls = StokerControls, BoilerPressure = Pressure, TenderCoal = TenderCoal, AirFlow = Air }, Fire);
            TenderCoal -= stoked.Drawn;
            Stoked += stoked.Fed;
            stokerSteam = stoked.SteamUsed;
        }

        var saturation = Water.SaturationTemperature(Pressure);
        var burned = Fire.Step(Dt, new FireInputs
        {
            AirFlow = Air,
            DoorOpening = Door,
            StartupMultiplier = StartupMultiplier,
            BoilerTemperature = saturation,
            Speed = Standing ? 0f : 15f,
            JetOpening = JetValve,
            BoilerPressure = Pressure,
        });
        CoalBurned += burned;

        var flow = Injector.Step(Dt, new InjectorInputs
        {
            SteamValve = InjectorSteam ?? InjectorLever,
            WaterValve = InjectorFixedWater ? 1f : InjectorSteam.HasValue ? InjectorLever : (float?)null,
            BoilerPressure = Pressure,
            TenderWater = TenderWater,
            BoilerSpace = 10_000f,
            TenderWaterTemperature = 15f,
        }, Water);
        InjectorBroke |= flow.State == InjectorState.Broken;
        Overflowed += flow.Overflow * Dt;
        TenderWater = Math.Max(0f, TenderWater - flow.TenderDraw * Dt);
        if (SecondInjector != null)
        {
            var second = SecondInjector.Step(Dt, new InjectorInputs
            {
                SteamValve = SecondInjectorLever,
                WaterValve = SecondInjectorFixedWater ? 1f : null,
                BoilerPressure = Pressure,
                TenderWater = TenderWater,
                BoilerSpace = 10_000f,
                TenderWaterTemperature = 15f,
            }, Water);
            TenderWater = Math.Max(0f, TenderWater - second.TenderDraw * Dt);
            var both = flow.WaterIn + second.WaterIn;
            if (both > 0f)
                flow.FeedTemperature = (flow.FeedTemperature * flow.WaterIn + second.FeedTemperature * second.WaterIn) / both;
            flow.WaterIn = both;
            flow.SteamUsed += second.SteamUsed;
            SecondFed += second.WaterIn * Dt;
        }

        var pumped = 0f;
        var pumpWarmth = 0f;
        if (Pump != null)
        {
            PumpFlow = Pump.Step(Dt, new FeedPumpInputs
            {
                Valve = PumpValve,
                BoilerPressure = Pressure,
                BoilerSpace = 10_000f,
                TenderWater = TenderWater,
                TenderWaterTemperature = 15f,
                ExhaustFlow = EngineSteam,
                FullExhaustFlow = FullWork,
                ChestPressure = EngineSteam > 0.05f ? 0.8f * Pressure : 1f,
            }, Water);
            TenderWater = Math.Max(0f, TenderWater - PumpFlow.TenderDraw * Dt);
            pumped = PumpFlow.WaterIn;
            pumpWarmth = PumpFlow.WaterIn * 4190f * Math.Max(0f, saturation - PumpFlow.FeedTemperature);
            stokerSteam += PumpFlow.SteamUsed;
        }

        var steamOut = EngineSteam + BoosterSteam + AirPumpSteam + BlowerFlow + flow.SteamUsed + stokerSteam + Fire.JetSteamFlow;
        var blown = Pressure > 1.5f ? Blowdown * BlowdownRate : 0f;
        var heat = Fire.Heat - LossPerDegree * (saturation - 20f) - steamOut * Latent - flow.WaterIn * 4190f * Math.Max(0f, saturation - flow.FeedTemperature)
                   - pumpWarmth;
        // A boiler raised from low pressure takes more heat a bar there, its
        // water's boiling point rising steeply (about 100 × p^0.25 °C).
        var perBar = saturationCurve ? HeatPerBar * MathF.Pow(13f / Math.Max(1f, Pressure), 0.75f) : HeatPerBar;
        Pressure += heat / perBar * Dt;
        if (Pressure > SafetyValve)
        {
            BlownOff += (Pressure - SafetyValve) * perBar / Latent;
            Pressure = SafetyValve;
        }
        SteamMade += steamOut * Dt;

        var total = CrownMass + WaterMass;
        Solids = (Solids * total + FeedPpm * (flow.WaterIn + pumped) * Dt - Solids * blown * Dt) / total;
        WaterMass += (flow.WaterIn + pumped - steamOut - blown) * Dt;
        if (Impurities != null)
        {
            Impurities.Step(Dt, new BoilerWaterInputs
            {
                WaterMass = CrownMass + WaterMass, Fed = (flow.WaterIn + pumped) * Dt, BlownDown = blown * Dt,
                Work = Math.Min(1f, EngineSteam / FullWork), Fullness = Glass,
            });
            Solids = Impurities.Concentration;
        }
        Log.Add(actions);
    }

    /// <summary>Throws grouped into rounds: throws closer than the fireman's gap between rounds.</summary>
    public List<int> Rounds()
    {
        var rounds = new List<int>();
        for (var i = 0; i < Throws.Count; i++)
        {
            if (i == 0 || Throws[i] - Throws[i - 1] > AutoFireman.HurriedRoundGap)
                rounds.Add(0);
            rounds[^1]++;
        }
        return rounds;
    }
}

/// <summary>An engine's figures for the <see cref="Footplate"/>: its firebox, grate, draft, and boiler.</summary>
internal sealed record FootplateEngine(FireboxParameters Firebox, float BlowerSteam, float PassiveAir, float HeatPerBar, float SafetyValve)
{
    public GrateCharacter? Character { get; init; }

    /// <summary>The grate's area, m²; 0 leaves it unmeasured.</summary>
    public float GrateArea { get; init; }

    /// <summary>Whether <see cref="HeatPerBar"/> is the figure at 13 bar, rising toward low pressure as water's boiling point does.</summary>
    public bool SaturationCurve { get; init; }

    /// <summary>The engine's steam at full work, kg/s.</summary>
    public float FullWorkSteam { get; init; } = Footplate.FullWorkSteam;

    /// <summary>The test footplate's S282-like engine.</summary>
    public static FootplateEngine S282Like => new(Footplate.S282, 0.5f, 0.5f, 1.6e8f, 15f);

    /// <summary>Stock S060 as the mod fits it: 60 kg / 180 s firebox, blower 0.4, natural draft 0.3, 15.5 bar valve, 2.2 kg/s full work.</summary>
    public static FootplateEngine S060 => new(new FireboxParameters(60f, 180f, 0.5f, 6f, 5f, 15f), 0.4f, 0.3f, 8.5e7f, 15.5f)
    {
        Character = new GrateCharacter { BackRowDraft = 1.04f, FrontRowDraft = 0.96f, SideDraft = 1.04f, OverFireMixing = 0.8f },
        GrateArea = 1.67f,
        FullWorkSteam = 2.2f,
    };

 public static FootplateEngine Fef3 => new(new FireboxParameters(200f, 140f, 0.5f, 10f, 5f, 15f), 0.85f, 0.9f, 4e8f, 21.7f)
    {
        Character = new GrateCharacter { BackRowDraft = 1.08f, FrontRowDraft = 0.92f, OverFireMixing = 1.25f, ClinkerFactor = 0.7f, AshFactor = 0.6f },
        GrateArea = 9.29f,
        FullWorkSteam = 10f,
    };

    /// <summary>The FEF-3's stoker at full speed, firebox kg/s.</summary>
    public const float Fef3Stoker = 3.33f;

    /// <summary>LittleNiko36's S484-840 as the mod fits it: a 240 kg, 168 s firebox, an MB stoker of 2.0 kg/s (8 tender kg/s over 4), the FEF-3's draft and valve.</summary>
    public static FootplateEngine S484840 => new(new FireboxParameters(240f, 168f, 0.5f, 10f, 5f, 15f), 0.85f, 0.9f, 4e8f, 21.7f)
    {
        Character = new GrateCharacter { BackRowDraft = 1.08f, FrontRowDraft = 0.92f, OverFireMixing = 1.25f },
        GrateArea = 9.29f,
        FullWorkSteam = 10f,
    };

    public const float S484840Stoker = 2f;

    /// <summary>The NYC Hudson as the mod fits it: a 180 kg, 124 s firebox, a Standard HT of 2.5 kg/s (10 tender kg/s over 4), its blower and draft (0.8, 0.75), its 280 psi valve.</summary>
    public static FootplateEngine Hudson => new(new FireboxParameters(180f, 124f, 0.5f, 10f, 5f, 15f), 0.8f, 0.75f, 3.5e8f, 20.3f)
    {
        Character = new GrateCharacter { ClinkerFactor = 1.1f, AshFactor = 1.1f },
        GrateArea = 7.7f,
        FullWorkSteam = 10f,
    };

    public const float HudsonStoker = 2.5f;

    /// <summary>The QJ as the mod fits it: a 160 kg, 146 s firebox, its C-3 of 2.5 kg/s (10 tender kg/s over 4), its blower and draft (0.6, 0.66), the maker's 17.3 bar valve.</summary>
    public static FootplateEngine Qj => new(new FireboxParameters(160f, 146f, 0.5f, 10f, 5f, 15f), 0.6f, 0.66f, 3e8f, 17.3f)
    {
        Character = new GrateCharacter { ClinkerFactor = 1.2f, AshFactor = 1.5f },
        GrateArea = 6.8f,
        FullWorkSteam = 8f,
    };

    public const float QjStoker = 2.5f;

    /// <summary>
    /// Lilla and Cruzer's JK3: its stock 70 kg, 200 s firebox (start-up
    /// pressure 13 bar), its fitted blower and natural draft (BlowerFit,
    /// 0.2 and 0.15 kg/s), its measured grate and firebox character, and its
    /// 15 bar safety valve; a small shunter's boiler, about 4.5 t of water
    /// and its steel (inferred), 8.9e7 J a bar at 13 bar, 6e8 at 1.
    /// </summary>
    public static FootplateEngine Jk3 => new(new FireboxParameters(70f, 200f, 0.5f, 4f, 5f, 15f), 0.2f, 0.15f, 8.9e7f, 15f)
    {
        SaturationCurve = true,
        Character = new GrateCharacter { BackRowDraft = 0.94f, FrontRowDraft = 1.08f, SideDraft = 1.03f, OverFireMixing = 0.85f },
        GrateArea = 1.430f,
    };
}
