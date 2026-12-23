using System.Diagnostics;
using RealisticFiring.Core;
using Xunit;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// An engine left standing over a clock skip (<see cref="StandingEngine"/>):
/// the long steps against fine ticking, a banked fire against a spread one,
/// and the limits that keep a skip from doing harm.
/// </summary>
public class StandingEngineTests
{
    private const float Hour = 3600f;

    private readonly ITestOutputHelper output;

    public StandingEngineTests(ITestOutputHelper output) => this.output = output;

    // The S282's and S060's figures from the game and the mod's blower fits.
    private sealed record Loco(string Name, float Box, float BurnTime, float Dump, float Volume, float Carried, float Valve,
        float Conductance, float Crown, float Aspect, float Blower, float Natural);

    private static readonly Loco S282 = new("S282", 150f, 120f, 10f, 16978f, 12389f, 15f, 1288f, 0.6f, 5.2f, 0.5f, 0.6f);
    private static readonly Loco S060 = new("S060", 60f, 180f, 4f, 4798f, 3431f, 15.5f, 513f, 0.65f, 3.7f, 0.4f, 0.3f);

    private static Loco Get(string name) => name == "S282" ? S282 : S060;

    // Saturated water and steam by simple fits, in doubles, watching the
    // engine at every step for the harm a skip must not do.
    private sealed class Vessel : IStandingBoiler
    {
        private readonly double volume;
        private double heat, mass, water;
        private double temperature;

        public Vessel(double volume, double mass, double pressure)
        {
            this.volume = volume;
            this.mass = mass;
            var t = Saturation(pressure);
            heat = mass * Water(t) + SteamMass(t) * Latent(t);
            Settle();
            Highest = 0f;
        }

        public Func<bool>? Alight { get; set; }

        /// <summary>The highest pressure settled at, within a step before the valves lift as well.</summary>
        public float Highest { get; private set; }

        public float LowestAlight { get; private set; } = float.MaxValue;

        private static double Saturation(double p) => 100 * Math.Pow(p, 0.2525);
        private static double Boils(double t) => Math.Pow(t / 100, 1 / 0.2525);
        private static double Water(double t) => BoilerMetal.WaterHeat * t;
        private static double Latent(double t) => 2.257e6 - 2700 * (t - 100);
        private static double WaterVolume(double t) => t < 100 ? ColdWater.SpecificVolume((float)t) : 1.0435 + 0.0011 * (t - 100);
        private static double SteamVolume(double t) => 1720 * Math.Pow(Math.Max(1, Boils(t)), -0.951);

        private double SteamMass(double t) =>
            t < 100 ? 0 : Math.Max(0, (volume - mass * WaterVolume(t)) / (SteamVolume(t) - WaterVolume(t)));

        public float Pressure => (float)Math.Max(1, Boils(temperature));
        public float WaterTemperature => (float)temperature;
        public float Mass => (float)mass;
        public float Level => (float)(water / volume);
        public float LevelAt(float pressure) => (float)(mass * WaterVolume(Saturation(pressure)) / volume);
        public void AddHeat(float joules) => heat += joules;

        public float Feed(float kg)
        {
            mass += kg;
            heat += kg * Water(20f);
            return kg;
        }

        public void RemoveSteam(float kg)
        {
            heat -= kg * (Water(temperature) + Latent(temperature));
            mass -= kg;
        }

        public void RemoveWater(float kg)
        {
            heat -= kg * Water(temperature);
            mass -= kg;
        }

        public void Settle()
        {
            double low = 0, high = 260;
            for (var i = 0; i < 40; i++)
            {
                var t = 0.5 * (low + high);
                if (mass * Water(t) + SteamMass(t) * Latent(t) < heat) low = t;
                else high = t;
            }
            temperature = 0.5 * (low + high);
            water = (mass - SteamMass(temperature)) * WaterVolume(temperature);
            Highest = Math.Max(Highest, Pressure);
            if (Alight != null && Alight())
                LowestAlight = Math.Min(LowestAlight, Level);
        }
    }

    private enum Laid
    {
        Spread,
        Back,
        BackAndMiddle,
    }

    private sealed class Standing
    {
        public FireModel Fire = null!;
        public BoilerMetal Steel = null!;
        public Vessel Boiler = null!;
        public StandingConditions Left = null!;

        public StandingResult Stand(float hours) => StandingEngine.Stand(hours * Hour, Fire, Steel, Boiler, Left);
        public float Gauge => Boiler.Pressure - 1f;
    }

    private static Standing Leave(Loco loco, Laid laid, float coal, float damper = 0f, float blower = 0f, float gauge = 12f, float water = 1f, float door = 0f)
    {
        var fire = new FireModel(new FireboxParameters(loco.Box, loco.BurnTime, 0.5f, loco.Dump, 5f, 15f));
        var zones = fire.SaveZones();
        var under = laid == Laid.Spread ? 9 : laid == Laid.Back ? 3 : 6;
        for (var i = 0; i < under; i++)
        {
            zones[i * 4] = 0.3f * coal / under;
            zones[i * 4 + 1] = 0.7f * coal / under;
        }
        Assert.True(fire.RestoreZones(true, zones));
        var boiler = new Vessel(loco.Volume, water * loco.Carried, gauge + 1f) { Alight = () => fire.FireOn };
        var draft = new SteamDraft(loco.Blower, loco.Natural, 1.95f, loco.Valve);
        return new Standing
        {
            Fire = fire,
            Boiler = boiler,
            Steel = new BoilerMetal(loco.Carried, boiler.WaterTemperature),
            Left = new StandingConditions
            {
                Draft = pressure =>
                {
                    var steam = draft.BlowerSteam(pressure, blower);
                    return new StandingDraft { Air = draft.Air(0f, steam, damper), BoilerSteam = steam };
                },
                Door = door,
                ExteriorConductance = loco.Conductance,
                SafetyValve = loco.Valve,
                CrownSheet = loco.Crown,
            },
        };
    }

    private static EngineWatch Watch(Standing s, Loco loco, bool crew = false)
    {
        var draft = new SteamDraft(loco.Blower, loco.Natural, 1.95f, loco.Valve);
        return s.Left.Watch = new EngineWatch
        {
            RaiseSteam = crew,
            ShopPressure = crew ? 10f : 0f,
            Open = p =>
            {
                var steam = draft.BlowerSteam(crew ? 10f : p, 1f);
                return new StandingDraft { Air = draft.Air(0f, steam, 1f), BoilerSteam = crew ? 0f : steam };
            },
            Shut = p => new StandingDraft { Air = draft.Air(0f, 0f, 0f) },
            TakeCoal = kg => kg,
            FeedWater = s.Boiler.Feed,
        };
    }

    [Theory]
    [InlineData("S282", 8)]
    [InlineData("S282", 24)]
    [InlineData("S060", 8)]
    [InlineData("S060", 24)]
    public void Watchman(string name, int hours)
    {
        var loco = Get(name);
        foreach (var bank in new[] { false, true })
        foreach (var low in new[] { false, true })
        {
            var coal = 0.7f * loco.Box;
            var s = Leave(loco, bank ? Laid.Back : Laid.Spread, coal, bank ? 0f : 1f, water: low ? 0.76f : 1f);
            var watch = Watch(s, loco);
            var result = s.Stand(hours);
            Assert.True(s.Fire.FireOn && result.Steps <= StandingEngine.MostSteps, $"{name} {hours} h bank {bank} low {low}: {result.Fire}");
            Assert.Equal(low, watch.Fed > 0f);
            Assert.InRange(Math.Abs(s.Fire.CoalMass + result.Burned - coal - watch.Added), 0f, 0.1f);
            if (bank && hours == 8) Assert.False(watch.Banked);
            if (!bank) Assert.True(watch.Banked);
        }
        var dry = Leave(loco, Laid.Spread, loco.Box, 1f, water: 0.7f);
        Watch(dry, loco).FeedWater = _ => 0f;
        Assert.Equal(StandingFire.LowWater, dry.Stand(hours).Fire);
        var bare = Leave(loco, Laid.Spread, 1f, 1f);
        Watch(bare, loco).TakeCoal = _ => 0f;
        Assert.False(bare.Stand(hours).Fire == StandingFire.In);
    }

    [Theory]
    [InlineData("S282", 8)]
    [InlineData("S282", 24)]
    [InlineData("S060", 8)]
    [InlineData("S060", 24)]
    public void SpotFire(string name, int hours)
    {
        var loco = Get(name);
        var s = Leave(loco, Laid.Spread, loco.Box);
        Watch(s, loco);
        var fire = new OilFire(s.Fire.Parameters);
        fire.Restore(true, OilFire.HotBrick, OilFire.HotOil, 0f);
        float fuel = 3000f;
        var result = StandingEngine.Stand(hours * Hour, fire, () => new OilFireInputs { TenderFuel = fuel, AirTemperature = 15f },
            kg => fuel -= kg, s.Steel, s.Boiler, s.Left);
        Assert.True(s.Gauge >= 2f && result.Burned > 0f && result.Steps <= StandingEngine.MostSteps,
            $"{name} {hours} h {s.Gauge} bar, {result.Burned} kg, {fire.OilTemperature} C");
    }

    [Fact]
    public void WatchmanCannotRelightOverLowWaterBetweenFirings()
    {
        var loco = Get("S060");
        var s = Leave(loco, Laid.Spread, loco.Box, water: 0.7f);
        Watch(s, loco).FeedWater = _ => 0f;
        var fire = new OilFire(s.Fire.Parameters);
        fire.Restore(false, OilFire.HotBrick, OilFire.HotOil, 0f);
        var result = StandingEngine.Stand(8f * Hour, fire, () => new OilFireInputs { TenderFuel = 1000f },
            _ => { }, s.Steel, s.Boiler, s.Left);
        Assert.Equal(StandingFire.LowWater, result.Fire);
        Assert.False(fire.FireOn);
        Assert.Equal(0f, result.Burned);
    }

    [Theory]
    [InlineData("S282")]
    [InlineData("S060")]
    public void ShortTripAndColdStart(string name)
    {
        var loco = Get(name);
        var s = Leave(loco, Laid.Spread, 0.7f * loco.Box, 1f);
        var watch = Watch(s, loco);
        s.Stand(0.1f);
        Assert.False(watch.Banked);
        foreach (var oil in new[] { false, true })
        {
            s = Leave(loco, Laid.Spread, 0f, gauge: 0f);
            s.Fire.Extinguish();
            s.Boiler.AddHeat(-75f * s.Boiler.Mass * BoilerMetal.WaterHeat);
            s.Boiler.Settle();
            s.Steel = new BoilerMetal(loco.Carried, 25f);
            watch = Watch(s, loco, true);
            var result = oil ? StandingEngine.Stand(2f * Hour, new OilFire(s.Fire.Parameters),
                () => new OilFireInputs { TenderFuel = 3000f, AirTemperature = 15f }, _ => { }, s.Steel, s.Boiler, s.Left) : s.Stand(2f);
            Assert.True(s.Boiler.Pressure >= loco.Valve - 1.5f,
                $"{name} oil {oil} {s.Gauge} bar, {result.Burned} kg, {watch.Fed} water");
        }
    }

    // The same engine ticked as the game does, only finer than a skip's steps
    // by hundreds: every flow by itself each tick, the safety valve popping
    // at its lift and seating under it.
    private static void Tick(Standing engine, float hours, float dt = 0.5f)
    {
        var (fire, boiler, left) = (engine.Fire, engine.Boiler, engine.Left);
        var blowing = false;
        for (var i = 0; i < (int)(hours * Hour / dt); i++)
        {
            var draft = left.Draft(boiler.Pressure);
            fire.Step(dt, new FireInputs
            {
                AirFlow = draft.Air, DoorOpening = left.Door, StartupMultiplier = 1f,
                BoilerTemperature = boiler.WaterTemperature, BoilerPressure = boiler.Pressure,
            });
            boiler.AddHeat(fire.Heat * dt - (boiler.WaterTemperature - left.Ambient) * left.ExteriorConductance * dt);
            boiler.AddHeat(engine.Steel.Exchange(dt, boiler.WaterTemperature, boiler.Mass * BoilerMetal.WaterHeat));
            blowing = boiler.Pressure > left.SafetyValve || blowing && boiler.Pressure > left.SafetyValve - 0.02f;
            boiler.RemoveSteam((draft.BoilerSteam + (blowing ? 6f : 0f)) * dt);
            boiler.Settle();
        }
    }

    [Theory]
    [InlineData("S282", "Back", 0f)]
    [InlineData("S282", "BackAndMiddle", 0f)]
    [InlineData("S282", "Spread", 0f)]
    [InlineData("S282", "Spread", 1f)]
    [InlineData("S060", "BackAndMiddle", 0f)]
    [InlineData("S060", "Spread", 1f)]
    public void ASkipEndsWhereFineTickingDoes(string name, string how, float damper)
    {
        var loco = Get(name);
        var laid = Enum.Parse<Laid>(how);
        var skipped = Leave(loco, laid, 0.7f * loco.Box, damper);
        var ticked = Leave(loco, laid, 0.7f * loco.Box, damper);
        const float hours = 3f;
        var steps = skipped.Stand(hours).Steps;
        Tick(ticked, hours);
        output.WriteLine($"{name} {how}, damper {damper:P0}, {hours} h in {steps} steps against {hours * Hour / 0.5f:F0} ticks: " +
                         $"{skipped.Gauge:F2} / {ticked.Gauge:F2} bar, {skipped.Boiler.Mass:F0} / {ticked.Boiler.Mass:F0} kg of water, " +
                         $"{skipped.Fire.CoalMass:F1} / {ticked.Fire.CoalMass:F1} kg of coal, {skipped.Fire.AshMass:F2} / {ticked.Fire.AshMass:F2} of ash, " +
                         $"{skipped.Fire.ClinkerMass:F2} / {ticked.Fire.ClinkerMass:F2} of clinker");
        Assert.InRange(skipped.Gauge, ticked.Gauge - 0.15f, ticked.Gauge + 0.15f);
        Assert.InRange(skipped.Boiler.Mass, 0.99f * ticked.Boiler.Mass, 1.01f * ticked.Boiler.Mass);
        Assert.InRange(skipped.Fire.CoalMass, ticked.Fire.CoalMass - 0.015f * loco.Box, ticked.Fire.CoalMass + 0.015f * loco.Box);
        Assert.InRange(skipped.Fire.AshMass, ticked.Fire.AshMass - 0.2f, ticked.Fire.AshMass + 0.2f);
    }

    [Theory]
    [InlineData("S282")]
    [InlineData("S060")]
    public void ABankedFireOutlastsASpreadOne(string name)
    {
        var loco = Get(name);
        var coal = 0.7f * loco.Box;
        var lasted = new Dictionary<string, float>();
        foreach (var (how, laid, damper) in new[]
                 {
                     ("heaped at the back, damper shut", Laid.Back, 0f), ("over the back and middle, damper shut", Laid.BackAndMiddle, 0f),
                     ("spread, damper shut", Laid.Spread, 0f), ("spread, damper open", Laid.Spread, 1f),
                 })
        {
            var night = Leave(loco, laid, coal, damper);
            night.Stand(8f);
            var long_ = Leave(loco, laid, coal, damper).Stand(48f);
            lasted[how] = long_.FireLasted / Hour;
            output.WriteLine($"{name} {coal:F0} kg {how}: in for {lasted[how]:F1} h; after 8 h {night.Gauge:F1} bar, water {night.Boiler.Level:F2}, " +
                             $"{night.Fire.CoalMass:F0} kg of coal, {night.Fire.AshMass:F1} kg of ash");
        }
        Assert.True(lasted["heaped at the back, damper shut"] > 2f * lasted["spread, damper shut"]);
        Assert.True(lasted["over the back and middle, damper shut"] > 1.15f * lasted["spread, damper shut"]);
        Assert.True(lasted["spread, damper shut"] > 3f * lasted["spread, damper open"]);
        Assert.True(lasted["heaped at the back, damper shut"] > 8f);
    }

    // As the guide says to: the fire pulled back to the door twice over with the
    // fire iron, then covered with shovelfuls thrown under the door and to the back corners.
    [Theory]
    [InlineData("S282", 6f)]
    [InlineData("S060", 4f)]
    public void TheToolsAPlayerHasBankAFireOvernight(string name, float shovel)
    {
        var loco = Get(name);
        Standing Fired(bool bank)
        {
            var engine = Leave(loco, Laid.Spread, 0.4f * loco.Box);
            for (var again = 0; bank && again < 2; again++)
                for (var zone = 8; zone >= 3; zone--)
                    engine.Fire.Push((GrateZone)zone, GrateDirection.Back);
            for (var i = 0; engine.Fire.CoalMass < 0.75f * loco.Box; i++)
                engine.Fire.AddCoal(shovel, (GrateZone)(i % (bank ? 3 : 9)));
            return engine;
        }
        var banked = Fired(true);
        var spread = Fired(false);
        var had = banked.Fire.CoalMass;
        var (night, day) = (banked.Stand(8f), spread.Stand(8f));
        output.WriteLine($"{name}: {had:F0} kg banked, {banked.Fire.CoalMass:F0} kg after 8 h at {banked.Gauge:F1} bar; spread, {day.Fire} after {day.FireLasted / Hour:F1} h, {spread.Gauge:F1} bar");
        Assert.Equal(StandingFire.In, night.Fire);
        Assert.True(banked.Fire.CoalMass > 0.4f * had);
        Assert.Equal(StandingFire.BurnedOut, day.Fire);
    }

    [Fact]
    public void WhatIsLeftOfABankCanBeBroughtRound()
    {
        var engine = Leave(S282, Laid.Back, 105f);
        Assert.Equal(StandingFire.In, engine.Stand(8f).Fire);
        var banked = engine.Fire.Heat;
        // Pushed forward over the bars, a few shovelfuls over it, and the blower on.
        for (var zone = 0; zone < 6; zone++)
            engine.Fire.Push((GrateZone)zone, GrateDirection.Front);
        for (var i = 0; i < 6; i++)
            engine.Fire.AddCoal(6f, engine.Fire.NeediestZone());
        for (var i = 0; i < 600; i++)
            engine.Fire.Step(0.5f, new FireInputs { AirFlow = 2f, StartupMultiplier = 1f, BoilerTemperature = 120f });
        output.WriteLine($"{banked / 1e6f:F2} MW banked, {engine.Fire.Heat / 1e6f:F2} MW five minutes after drawing it up");
        Assert.True(engine.Fire.FireOn && engine.Fire.Heat > 3e6f, $"{banked:F0} W banked, {engine.Fire.Heat:F0} W drawn up");
    }

    // Any fire, water, damper, blower and grade: the pressure never passes the
    // safety valves', and no fire burns with the crown sheet near bare.
    [Fact]
    public void NoSkipOverpressuresABoilerOrBaresACrownSheetOverAFire()
    {
        var clock = Stopwatch.StartNew();
        var died = 0;
        foreach (var loco in new[] { S282, S060 })
        foreach (var coal in new[] { 0.2f, 1f })
        foreach (var (damper, blower) in new[] { (0f, 0f), (1f, 0f), (1f, 1f) })
        foreach (var water in new[] { 0.7f, 0.8f, 0.9f, 1.05f })
        foreach (var grade in new[] { -0.03f, 0f, 0.03f })
        {
            var engine = Leave(loco, Laid.Spread, coal * loco.Box, damper, blower, gauge: loco.Valve - 1.1f, water: water);
            engine.Left.OverCrown = level => BoilerTilt.AtBackhead(level, grade, loco.Aspect);
            var short_ = StandingEngine.ShortOfWater(engine.Boiler, engine.Left);
            var result = engine.Stand(4f);
            var told = $"{loco.Name}, {coal * loco.Box:F0} kg, damper {damper}, blower {blower}, water {water}, grade {grade}: {result.Fire}";
            Assert.True(engine.Boiler.Highest <= loco.Valve + 0.6f, $"{told}, up to {engine.Boiler.Highest:F2} bar");
            Assert.True(engine.Boiler.Pressure <= loco.Valve + 0.01f, told);
            Assert.True(engine.Boiler.LowestAlight == float.MaxValue
                        || BoilerTilt.AtBackhead(engine.Boiler.LowestAlight, grade, loco.Aspect) > loco.Crown + 0.01f || short_,
                $"{told}, water down to {engine.Boiler.LowestAlight:F3} alight");
            if (short_)
                Assert.True(result.Fire == StandingFire.LowWater && result.Burned < 1f, $"{told}, {result.Burned:F1} kg burned");
            if (result.Fire == StandingFire.LowWater)
                died++;
        }
        output.WriteLine($"{died} of 144 died down for low water, in {clock.ElapsedMilliseconds} ms");
        Assert.InRange(died, 10, 120);
    }

    [Fact]
    public void TheFireDiesDownBeforeTheWaterReachesTheCrownSheet()
    {
        // Full of coal, damper and blower open, the water a little over the alarm.
        var engine = Leave(S282, Laid.Spread, 150f, damper: 1f, blower: 1f, gauge: 13.9f, water: 0.86f);
        var result = engine.Stand(8f);
        output.WriteLine($"neglected: {result.Fire} after {result.FireLasted / 60f:F0} min, {engine.Boiler.LowestAlight:F3} over a crown at {S282.Crown}, " +
                         $"{engine.Fire.CoalMass:F0} kg of coal left, {result.BlownOff:F0} kg blown off, {engine.Gauge:F1} bar");
        Assert.Equal(StandingFire.LowWater, result.Fire);
        Assert.False(engine.Fire.FireOn);
        Assert.True(engine.Fire.CoalMass > 1f);
        Assert.InRange(engine.Boiler.LowestAlight, S282.Crown + 0.05f, S282.Crown + 0.07f);
    }

    // A skip that ends just as the water runs short: nothing looked at it after the last step, and she woke with the fire in.
    [Theory]
    [InlineData(1f)]
    [InlineData(0.999f)]
    public void WaterShortAtTheLastStepPutsTheFireOutToo(float share)
    {
        Standing Neglected() => Leave(S282, Laid.Spread, 150f, damper: 1f, blower: 1f, gauge: 13.9f, water: 0.86f);
        var alight = Neglected().Stand(8f).FireLasted;
        var engine = Neglected();
        var result = engine.Stand(share * alight / Hour);
        var short_ = StandingEngine.ShortOfWater(engine.Boiler, engine.Left);
        output.WriteLine($"{alight:F0} s to low water; after {result.Seconds:F0} s {result.Fire}, short of water {short_}");
        Assert.Equal(!short_, engine.Fire.FireOn);
        Assert.Equal(short_ ? StandingFire.LowWater : StandingFire.In, result.Fire);
        if (share == 1f)
            Assert.True(short_);
    }

    [Fact]
    public void AnOilFireIsPutOutAtTheLastStepToo()
    {
        var fire = new OilFire(new FireboxParameters(150f, 120f, 0.5f, 10f, 5f, 15f));
        fire.Restore(true, OilFire.HotBrick, 60f, 0f);
        var engine = Leave(S282, Laid.Spread, 0f);
        engine.Boiler.Alight = null;
        var level = engine.Boiler.Level;
        // Covered when it is looked at first, bared from the first step on.
        engine.Left.TubeLeak = _ => 0.5f * engine.Boiler.Mass / 10f;
        var result = StandingEngine.Stand(10f, fire, () => new OilFireInputs { FiringValve = 0.04f, Atomizer = 0.08f, AirTemperature = 15f, TenderFuel = 5000f },
            null!, engine.Steel, engine.Boiler, engine.Left);
        Assert.Equal(1, result.Steps);
        Assert.True(level > S282.Crown && !fire.FireOn && result.Fire == StandingFire.LowWater);
    }

    // The water shrinks a tenth from working pressure to cold, which alone is no cause to lose a bank.
    [Fact]
    public void WaterShrinkingAsItCoolsDoesNotPutOutABank()
    {
        var engine = Leave(S060, Laid.Back, 50f, water: 0.97f);
        Assert.Equal(StandingFire.In, engine.Stand(8f).Fire);
    }

    [Fact]
    public void ABoilerWithNoFireCoolsTowardTheAirAndNoFurther()
    {
        var engine = Leave(S060, Laid.Spread, 20f);
        engine.Fire.Extinguish();
        var result = engine.Stand(400f);
        Assert.InRange(engine.Boiler.WaterTemperature, 24.9f, 27f);
        Assert.True(result.Burned < 0.01f && engine.Fire.CoalMass > 19.9f && !engine.Fire.FireOn);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void NoTimeOrNonsenseChangesNothing(float hours)
    {
        var engine = Leave(S282, Laid.Spread, 80f);
        var zones = engine.Fire.SaveZones();
        Assert.Equal(0, engine.Stand(hours).Steps);
        Assert.Equal(zones, engine.Fire.SaveZones());
        Assert.InRange(engine.Gauge, 11.95f, 12.05f);
    }

    [Theory]
    [InlineData(12f)]
    [InlineData(24f * 30f)]
    public void ASkipOfAnyLengthTakesABoundedNumberOfSteps(float hours)
    {
        foreach (var laid in new[] { Laid.Back, Laid.Spread })
        {
            var steps = Leave(S282, laid, 150f).Stand(hours).Steps;
            output.WriteLine($"{hours} h, {laid}: {steps} steps");
            Assert.InRange(steps, 10, StandingEngine.MostSteps);
        }
    }

    [Fact]
    public void AnOilFireBurnsOnAsItWasLeft()
    {
        OilFire Burner()
        {
            var fire = new OilFire(new FireboxParameters(150f, 120f, 0.5f, 10f, 5f, 15f));
            fire.Restore(true, OilFire.HotBrick, 60f, 0f);
            return fire;
        }
        var (skipped, ticked) = (Burner(), Burner());
        var a = Leave(S282, Laid.Spread, 0f, 0.5f);
        var b = Leave(S282, Laid.Spread, 0f, 0.5f);
        a.Boiler.Alight = b.Boiler.Alight = null;
        OilFireInputs Left() => new() { FiringValve = 0.04f, Atomizer = 0.08f, Heater = 0f, AirTemperature = 15f, TenderFuel = 5000f };
        var drawn = 0f;
        var result = StandingEngine.Stand(Hour, skipped, Left, oil => drawn += oil, a.Steel, a.Boiler, a.Left);
        var burned = 0f;
        for (var i = 0; i < 36000; i++)
        {
            var inputs = Left();
            inputs.AirFlow = b.Left.Draft(b.Boiler.Pressure).Air;
            inputs.BoilerPressure = b.Boiler.Pressure;
            inputs.BoilerTemperature = b.Boiler.WaterTemperature;
            inputs.StartupMultiplier = 1f;
            burned += ticked.Step(0.1f, inputs);
            b.Boiler.AddHeat(ticked.Heat * 0.1f - (b.Boiler.WaterTemperature - 25f) * S282.Conductance * 0.1f);
            b.Boiler.AddHeat(b.Steel.Exchange(0.1f, b.Boiler.WaterTemperature, b.Boiler.Mass * BoilerMetal.WaterHeat));
            b.Boiler.RemoveSteam((ticked.AtomizerSteam + ticked.HeaterSteamUsed) * 0.1f + (b.Boiler.Pressure > 15f ? 0.6f : 0f));
            b.Boiler.Settle();
        }
        output.WriteLine($"oil over an hour: {result.Fire}, {drawn:F1} / {burned:F1} kg, {a.Gauge:F2} / {b.Gauge:F2} bar, " +
                         $"{a.Boiler.Mass:F0} / {b.Boiler.Mass:F0} kg of water");
        Assert.Equal(ticked.FireOn, skipped.FireOn);
        Assert.Equal(result.Burned, drawn);
        Assert.InRange(drawn, 0.97f * burned - 0.5f, 1.03f * burned + 0.5f);
        Assert.InRange(a.Gauge, b.Gauge - 0.3f, b.Gauge + 0.3f);
    }

    [Fact]
    public void AnOilFireShutOffStaysOutAndGathersNoOil()
    {
        var fire = new OilFire(new FireboxParameters(150f, 120f, 0.5f, 10f, 5f, 15f));
        fire.Restore(true, OilFire.HotBrick, 60f, 0f);
        fire.Extinguish();
        var engine = Leave(S282, Laid.Spread, 0f);
        engine.Boiler.Alight = null;
        var result = StandingEngine.Stand(8f * Hour, fire, () => new OilFireInputs { FiringValve = 0.5f, Atomizer = 0.5f, AirTemperature = 15f, TenderFuel = 5000f },
            null!, engine.Steel, engine.Boiler, engine.Left);
        Assert.True(!fire.FireOn && fire.PooledOil < 0.01f && fire.Vapor < 0.01f && result.Burned < 0.1f, $"{fire.PooledOil} kg pooled, {fire.Vapor} of vapor");
        Assert.True(engine.Gauge < 5f && fire.BrickTemperature < 300f);
    }

    [Fact]
    public void TheNoticeIsOneShortLine()
    {
        Assert.Equal("S282-012: fire still in, 1.3 bar", StandingReport.Line(new[] { new StandingReport("S282-012", StandingFire.In, "1.3 bar") }));
        var all = new[] { StandingFire.BurnedOut, StandingFire.LowWater, StandingFire.ShutOff, StandingFire.In, StandingFire.In }
            .Select((fire, i) => new StandingReport($"L-{i}", fire, "2 bar")).ToList();
        Assert.Equal("L-0: fire burned out, 2 bar; L-1: fire died down, water low, 2 bar; L-2: burner shut off, 2 bar; and 2 more", StandingReport.Line(all));

        // A melted plug is told first, and one past those named still told of.
        StandingReport Melted(int i) => new StandingReport($"P-{i}", StandingFire.LowWater, "2 bar", "fusible plug melted", plugMelted: true);
        all.Add(Melted(0));
        Assert.StartsWith("P-0: fusible plug melted, 2 bar; L-0: ", StandingReport.Line(all));
        all.AddRange(new[] { Melted(1), Melted(2), Melted(3) });
        Assert.EndsWith("P-2: fusible plug melted, 2 bar; and 6 more, 1 with the plug melted", StandingReport.Line(all));
    }
}
