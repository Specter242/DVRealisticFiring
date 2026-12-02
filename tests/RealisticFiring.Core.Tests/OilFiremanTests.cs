using RealisticFiring.Core;
using RealisticStackEffects;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class OilFiremanTests
{
    private readonly ITestOutputHelper output;

    public OilFiremanTests(ITestOutputHelper output) => this.output = output;

    private sealed class OilFootplate
    {
        public const float Dt = 0.05f;
        private const float HeatPerBar = 2.5e8f;
        private const float Latent = 1.95e6f;
        private const float LossPerDegree = 1500f;
        // The 2901's draft as the mod fits it: natural 1.0 kg/s, 2 kg of air a
        // kg of exhaust steam, and a period blower of 0.85 kg/s at 5.
        private const float BlowerSteam = 0.85f;
        public const float FullWorkSteam = 12f;
        public const float GlassMass = 8000f;

        private sealed class Steam : ISteamProperties
        {
            public float SteamEnthalpy(float pressure) => 2675f + 9f * (pressure - 1f);
            public float WaterEnthalpy(float temperature) => 4.19f * temperature;
            public float WaterTemperature(float enthalpy) => enthalpy / 4.19f;
            public float SaturationTemperature(float pressure) => 100f + 7f * (pressure - 1f);
        }

        private static readonly Steam Water = new Steam();

        public OilFootplate(float pressure = 14.5f, float oilTemperature = 60f, bool lit = true)
        {
            Fire = new OilFire(new FireboxParameters(200f, 100f, 0.6f));
            if (lit)
                Fire.PrepareFire();
            Fire.Restore(lit, lit ? OilFire.HotBrick : OilFire.ColdBrick, oilTemperature, 0f);
            Pressure = pressure;
            Fireman.Mode = FiremanMode.Road;
        }

        public OilFire Fire { get; }
        public Injector Injector { get; } = new Injector(new InjectorSpec(14.2f, 15f));
        public AutoOilFireman Fireman { get; } = new AutoOilFireman();
        public float Pressure;
        public float SafetyValve = 15f;
        public float WaterMass = 0.55f * GlassMass;
        public float EngineSteam;
        public bool Standing;
        public float Sand = 20f;
        public FiremanActions Last;
        public float Time;
        public float BlackTime;
        public float ThrownSand;

        /// <summary>The damper where the player holds it, or null for the fireman's.</summary>
        public float? HeldDamper;

        /// <summary>The atomizer where the cab holds it whatever he asks, or null for the fireman's.</summary>
        public float? HeldAtomizer;

        /// <summary>The superheater's elements hot enough that he cares for them shut off (superheater care on).</summary>
        public bool SuperheaterHot;

        public float Glass => WaterMass / GlassMass;
        public SteamDraft Draft => new SteamDraft(BlowerSteam, 1f, 2f, SafetyValve);
        public float BlowerFlow => Draft.BlowerSteam(Pressure, Last.Blower);
        public float Air => Draft.Air(EngineSteam, BlowerFlow, HeldDamper ?? Last.Damper);

        public void Run(float seconds, Action<OilFootplate>? each = null)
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
            var injectorState = Injector.State;
            Last = Fireman.Step(Dt, Fire, new FiremanReadings
            {
                Pressure = Pressure,
                SafetyValve = SafetyValve,
                Work = EngineSteam / FullWorkSteam,
                FullWorkSteam = FullWorkSteam,
                GlassMass = GlassMass,
                Throttle = EngineSteam > 0.05f ? 0.6f : 0f,
                Cutoff = Standing ? 0f : 0.5f,
                Standing = Standing,
                Glass = Glass,
                TenderWater = 40_000f,
                TenderCoal = 20_000f,
                Injector = injectorState,
                InjectorCrack = Injector.Spec.CrackOpening,
                InjectorStartPressure = Injector.Spec.StartPressure,
                InjectorFullFeed = Injector.FullDelivery(Pressure),
                InjectorLeast = Injector.Spec.LeastShare(Pressure),
                Sand = Sand,
                SuperheaterCareEnabled = SuperheaterHot,
                SuperheaterHot = SuperheaterHot,
            });
            if (Last.Sand > 0f)
            {
                Sand -= Last.Sand;
                ThrownSand += Last.Sand;
                Fire.ThrowSand(Last.Sand, Math.Min(1f, EngineSteam / FullWorkSteam));
            }

            var saturation = Water.SaturationTemperature(Pressure);
            Fire.Step(Dt, new OilFireInputs
            {
                FiringValve = Last.FiringValve,
                Atomizer = HeldAtomizer ?? Last.Atomizer,
                Heater = Last.Heater,
                AirFlow = Air,
                Exhaust = Math.Min(1f, EngineSteam / FullWorkSteam),
                BoilerPressure = Pressure,
                BoilerTemperature = saturation,
                TenderFuel = 20_000f,
                StartupMultiplier = 1f,
            });
            if (Fire.StackSmoke >= AutoOilFireman.BlackSmoke)
                BlackTime += Dt;

            var flow = Injector.Step(Dt, new InjectorInputs
            {
                SteamValve = Last.Injector,
                BoilerPressure = Pressure,
                TenderWater = 40_000f,
                BoilerSpace = 20_000f,
                TenderWaterTemperature = 15f,
            }, Water);

            var steamOut = EngineSteam + BlowerFlow + Fire.AtomizerSteam + Fire.HeaterSteamUsed + flow.SteamUsed;
            var heat = Fire.Heat - LossPerDegree * (saturation - 20f) - steamOut * Latent
                       - flow.WaterIn * 4190f * Math.Max(0f, saturation - flow.FeedTemperature);
            Pressure = Math.Min(SafetyValve, Pressure + heat / HeatPerBar * Dt);
            WaterMass += (flow.WaterIn - steamOut) * Dt;
        }
    }

    [Fact]
    public void OnTheRoadHeHoldsThePressureWithAHazeAtTheStack()
    {
        var engine = new OilFootplate();
        engine.EngineSteam = 6f;
        engine.Run(300f);
        engine.BlackTime = 0f;
        float low = float.MaxValue, lowGlass = 1f, atomLow = float.MaxValue, atomHigh = 0f, oilLow = float.MaxValue, oilHigh = 0f;
        engine.EngineSteam = 9f;
        engine.Run(600f, e =>
        {
            low = Math.Min(low, e.Pressure);
            lowGlass = Math.Min(lowGlass, e.Glass);
            if (e.Time > 330f)
            {
                atomLow = Math.Min(atomLow, e.Fire.Atomizing);
                atomHigh = Math.Max(atomHigh, e.Fire.Atomizing);
            }
            oilLow = Math.Min(oilLow, e.Fire.OilTemperature);
            oilHigh = Math.Max(oilHigh, e.Fire.OilTemperature);
        });
        output.WriteLine($"pressure low {low:F2}, glass low {lowGlass:F2}, black {engine.BlackTime:F0} s, atomizing {atomLow:F2}-{atomHigh:F2}, " +
                         $"oil {oilLow:F0}-{oilHigh:F0} C, excess air {engine.Fire.ExcessAir:F2}, valve {engine.Last.FiringValve:F2}, " +
                         $"atomizer {engine.Last.Atomizer:F2}, damper {engine.Last.Damper:F2}, trim {engine.Fireman.Trim:F2}");
        var target = AutoOilFireman.PressureFor(FiremanMode.Road, engine.SafetyValve);
        Assert.True(engine.Fire.FireOn);
        Assert.True(low >= target - 1.5f, $"pressure fell to {low:F2}");
        Assert.True(engine.BlackTime < 60f, $"black for {engine.BlackTime:F0} s");
        Assert.InRange(atomLow, 0.9f, 2.5f);
        Assert.InRange(atomHigh, 0.9f, 2.5f);
        Assert.InRange(oilLow, OilFire.WarmOil, OilFire.HotOil);
        Assert.InRange(oilHigh, OilFire.WarmOil, OilFire.HotOil);
    }

    [Fact]
    public void StandingHeKeepsALightFireLitAndClean()
    {
        var engine = new OilFootplate();
        engine.Standing = true;
        engine.Run(600f);
        output.WriteLine($"standing: fire {engine.Fire.FireOn}, valve {engine.Last.FiringValve:F2}, blower {engine.Last.Blower:F2}, " +
                         $"damper {engine.Last.Damper:F2}, excess air {engine.Fire.ExcessAir:F2}, pressure {engine.Pressure:F2}, black {engine.BlackTime:F0} s");
        Assert.True(engine.Fire.FireOn);
        Assert.True(engine.BlackTime < 30f);
        Assert.True(engine.Last.FiringValve >= engine.Fireman.LeastFire);
    }

    [Fact]
    public void PullingAwayShortOfSteamHeDoesNotSmokeBlackForLong()
    {
        // The 2901 in game (2026-10-10): standing a bar and a half short, he
        // opened the oil for the pressure as the engine started, and half of
        // it went unburned, black, for most of a minute.
        var engine = new OilFootplate(pressure: 19f);
        engine.SafetyValve = 21.5f;
        engine.Standing = true;
        engine.Run(120f);
        engine.BlackTime = 0f;
        engine.Standing = false;
        var drumming = 0f;
        engine.Run(30f, e => e.EngineSteam = Math.Min(9f, e.EngineSteam + 0.5f * OilFootplate.Dt));
        engine.Run(240f, e => drumming = Math.Max(drumming, e.Fire.Drumming));
        output.WriteLine($"black {engine.BlackTime:F0} s, drumming up to {drumming:P0}, pressure {engine.Pressure:F2}, valve {engine.Last.FiringValve:F2}, " +
                         $"damper {engine.Last.Damper:F2}, blower {engine.Last.Blower:F2}, stack {engine.Fire.StackSmoke:F2}");
        Assert.True(engine.BlackTime < 15f, $"black for {engine.BlackTime:F0} s");
        Assert.True(drumming < 0.2f, $"drummed {drumming:P0}");
    }

    // Wilfstor's 2901 (Discord, 2026-11-28): shut off, the stack went black
    // (with superheater care, the damper closed over a least fire), and the
    // cap that cut the oil for it held the valve at its least for 15 s once
    // the engineer opened up, then let it up half a percent a second; the
    // pressure fell from 17.4 to 16.4 bar running light, and to 13.3 working.
    private OilFootplate ShutOffAndOpenedUpHard(bool superheaterCare, Action<OilFootplate> each)
    {
        var engine = new OilFootplate(pressure: 19.5f);
        engine.SafetyValve = 21.5f;
        engine.EngineSteam = 4f;
        engine.Run(300f);
        engine.EngineSteam = 0f;
        engine.SuperheaterHot = superheaterCare;
        engine.Run(60f);
        engine.SuperheaterHot = false;
        engine.BlackTime = 0f;
        engine.EngineSteam = 10f;
        var opened = engine.Time;
        engine.Run(120f, e =>
        {
            if (Math.Abs(e.Time - opened - 5f) < 0.5f * OilFootplate.Dt || Math.Abs(e.Time - opened - 15f) < 0.5f * OilFootplate.Dt)
                output.WriteLine($"{e.Time - opened:F0} s open: valve {e.Last.FiringValve:F2}, pressure {e.Pressure:F2}, damper {e.Last.Damper:F2}, fire {(e.Fire.FireOn ? "on" : "out")}");
            each(e);
        });
        return engine;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShutOffAndOpenedUpHardHeOpensTheOilWithTheThrottle(bool superheaterCare)
    {
        float valveAt5 = 0f, valveAt15 = 0f, low = float.MaxValue;
        var engine = ShutOffAndOpenedUpHard(superheaterCare, e =>
        {
            var open = e.Time - 360f;
            if (open <= 5f)
                valveAt5 = e.Last.FiringValve;
            if (open <= 15f)
                valveAt15 = e.Last.FiringValve;
            low = Math.Min(low, e.Pressure);
        });
        var target = AutoOilFireman.PressureFor(FiremanMode.Road, engine.SafetyValve);
        output.WriteLine($"superheater care {superheaterCare}: valve {valveAt5:F2} at 5 s, {valveAt15:F2} at 15 s; pressure low {low:F2} of {target:F2}, " +
                         $"{engine.Pressure:F2} after 2 min; black {engine.BlackTime:F0} s");
        Assert.True(engine.Fire.FireOn);
        Assert.True(valveAt15 >= 0.4f, $"valve {valveAt15:F2} 15 s after opening up");
        if (!superheaterCare)
            Assert.True(valveAt5 >= 0.4f, $"valve {valveAt5:F2} 5 s after opening up");
        Assert.True(low >= target - 1.5f, $"pressure fell to {low:F2}");
        Assert.True(engine.BlackTime < 10f, $"black for {engine.BlackTime:F0} s");
    }

    [Fact]
    public void HeldBackForSmokeHeOpensTheOilAsTheStackClearsAndKeepsTheDamperOpen()
    {
        // Working hard, a black stack (the player shutting the damper a
        // moment) cuts the oil to its least; let go, the stack runs clear
        // with the draft of a hard-worked engine. In game the valve sat at
        // its least with the draft 539 % of the oil's need (the video) while
        // he shut the damper for the clear stack.
        var engine = new OilFootplate(pressure: 19.5f);
        engine.SafetyValve = 21.5f;
        engine.EngineSteam = 9f;
        engine.Run(300f);
        engine.HeldDamper = 0.02f;
        engine.Run(20f);
        var cut = engine.Last.FiringValve;
        engine.HeldDamper = null;
        float valveAt10 = 0f, leastDamper = 1f, low = float.MaxValue;
        var released = engine.Time;
        engine.Run(120f, e =>
        {
            if (e.Time - released <= 10f)
                valveAt10 = e.Last.FiringValve;
            leastDamper = Math.Min(leastDamper, e.Last.Damper);
            low = Math.Min(low, e.Pressure);
        });
        output.WriteLine($"cut to {cut:F2}; valve {valveAt10:F2} 10 s after, damper down to {leastDamper:F2}, pressure low {low:F2}, " +
                         $"{engine.Pressure:F2} after 2 min, valve {engine.Last.FiringValve:F2}");
        Assert.True(cut < 0.2f, $"cut only to {cut:F2}");
        Assert.True(valveAt10 >= 0.4f, $"valve {valveAt10:F2} 10 s after the stack cleared");
        Assert.True(leastDamper >= 0.5f, $"damper shut to {leastDamper:F2} with the oil held back");
        var target = AutoOilFireman.PressureFor(FiremanMode.Road, engine.SafetyValve);
        Assert.True(low >= target - 2f, $"pressure fell to {low:F2}");
    }

    [Fact]
    public void ShortOfAirHeCutsTheOilBackUntilTheStackClears()
    {
        // The player holds the damper nearly shut: more air cannot come, so
        // a black stack is too much oil, and he takes it off.
        var engine = new OilFootplate();
        engine.EngineSteam = 9f;
        engine.Run(120f);
        engine.HeldDamper = 0.4f;
        engine.BlackTime = 0f;
        engine.Run(300f);
        output.WriteLine($"black {engine.BlackTime:F0} s of 300, valve {engine.Last.FiringValve:F2}, stack {engine.Fire.StackSmoke:F2}, " +
                         $"excess air {engine.Fire.ExcessAir:F2}, pressure {engine.Pressure:F2}");
        Assert.True(engine.BlackTime < 30f, $"black for {engine.BlackTime:F0} s");
        Assert.True(engine.Fire.StackSmoke < AutoOilFireman.BlackSmoke);
    }

    [Fact]
    public void StandingOnALightFireTheAtomizerDoesNotDrum()
    {
        var engine = new OilFootplate();
        engine.Standing = true;
        var drumming = 0f;
        engine.Run(300f, e => drumming = Math.Max(drumming, e.Time > 60f ? e.Fire.Drumming : 0f));
        output.WriteLine($"valve {engine.Last.FiringValve:F2}, atomizer {engine.Last.Atomizer:F3} ({engine.Fire.Atomizing:F1}x), drumming up to {drumming:P0}");
        Assert.True(drumming < 0.05f, $"drummed {drumming:P0}");
    }

    [Fact]
    public void WithTheAtomizerHeldShutHeRunsNoOilOntoHotBrick()
    {
        var engine = new OilFootplate(lit: false);
        engine.Fire.Restore(false, 1050f, 60f, 0f);
        engine.HeldAtomizer = 0f;
        var flarebacks = 0;
        engine.Run(20f, e => flarebacks += e.Fire.Flareback > 0f ? 1 : 0);
        output.WriteLine($"held shut: valve {engine.Last.FiringValve:F2}, vapor {engine.Fire.Vapor:F2} kg, pooled {engine.Fire.PooledOil:F2} kg, brick {engine.Fire.BrickTemperature:F0} C");
        Assert.Equal(0f, engine.Last.FiringValve);
        Assert.True(engine.Fire.Vapor < 0.01f && engine.Fire.PooledOil < 0.01f);
        Assert.Equal(0, flarebacks);

        // Let go, the atomizer first and then the oil: it catches on the hot
        // brick and stays lit, with nothing gathered to flare back.
        engine.HeldAtomizer = null;
        engine.Run(30f, e => flarebacks += e.Fire.Flareback > 0f ? 1 : 0);
        output.WriteLine($"freed: fire {(engine.Fire.FireOn ? "on" : "out")}, valve {engine.Last.FiringValve:F2}, atomizer {engine.Last.Atomizer:F3}, atomizing {engine.Fire.Atomizing:F1}x");
        Assert.True(engine.Fire.FireOn);
        Assert.Equal(0, flarebacks);
    }

    [Fact]
    public void WithTheFireOutHeRunsNoOilAndClearsTheBox()
    {
        var engine = new OilFootplate(lit: false);
        engine.Run(5f);
        Assert.False(engine.Fire.FireOn);
        Assert.Equal(0f, engine.Last.FiringValve);
        Assert.True(engine.Last.Blower > 0f);
        Assert.True(engine.Last.Notices.HasFlag(FiremanNotice.FireOut));
        Assert.Equal(0f, engine.Fire.PooledOil);
    }

    [Fact]
    public void ColdOilHeWarmsWithTheHeaterAndThenEases()
    {
        var engine = new OilFootplate(oilTemperature: 25f);
        engine.EngineSteam = 4f;
        engine.Run(1f);
        Assert.True(engine.Last.Heater > 0.9f);
        Assert.True(engine.Last.Notices.HasFlag(FiremanNotice.ColdOil));
        engine.Run(900f);
        output.WriteLine($"oil {engine.Fire.OilTemperature:F0} C, heater {engine.Last.Heater:F2}");
        Assert.InRange(engine.Fire.OilTemperature, OilFire.WarmOil, OilFire.HotOil);
        Assert.True(engine.Last.Heater < 0.5f);
    }

    private static OilFootplate Sooted(float soot)
    {
        var engine = new OilFootplate();
        var sooted = engine.Fire.Snapshot();
        sooted.FlueSoot = soot;
        engine.Fire.Mirror(sooted);
        return engine;
    }

    [Fact]
    public void SootedFluesAreSandedOnceAMinuteUntilClean()
    {
        var engine = Sooted(0.6f);
        engine.EngineSteam = 9f;
        engine.Run(30f);
        var first = engine.ThrownSand;
        engine.Run(25f);
        var withinAMinute = engine.ThrownSand;
        var cleaned = -1f;
        engine.Run(600f, e =>
        {
            if (cleaned < 0f && e.Fire.FlueSoot < AutoOilFireman.SootClear)
                cleaned = e.Time;
        });
        var atClean = engine.ThrownSand;
        engine.Run(600f);
        output.WriteLine($"sand {first:F1} kg at 30 s, {withinAMinute:F1} at 55 s; flues clean at {cleaned:F0} s after {atClean:F1} kg; {engine.ThrownSand:F1} kg ten minutes on, soot {engine.Fire.FlueSoot:F2}");
        Assert.Equal(AutoOilFireman.SandThrow, first, 3);
        Assert.Equal(first, withinAMinute, 3);
        Assert.InRange(cleaned, 0f, 600f);
        Assert.Equal(atClean, engine.ThrownSand, 3);
    }

    [Fact]
    public void SootedFluesWorkedOnAndOffAreSandedClean()
    {
        // The bench of #110: 3 minutes at 7 kg/s of 12, 2 shut off. Once a
        // throw every ten minutes, over half work, this took over an hour.
        var engine = Sooted(0.6f);
        for (var cycle = 0; cycle < 4; cycle++)
        {
            engine.EngineSteam = 7f;
            engine.Run(180f);
            engine.EngineSteam = 0f;
            engine.Run(120f);
        }
        output.WriteLine($"soot {engine.Fire.FlueSoot:F2} after 20 minutes, {engine.ThrownSand:F1} kg of sand");
        Assert.True(engine.Fire.FlueSoot < AutoOilFireman.SootToSand);
    }

    [Fact]
    public void AtAThirdOfFullWorkHeStillSands()
    {
        var engine = Sooted(0.6f);
        engine.EngineSteam = 4f;
        engine.Run(2400f);
        output.WriteLine($"soot {engine.Fire.FlueSoot:F2} after 40 minutes at a third, {engine.ThrownSand:F1} kg of sand");
        Assert.True(engine.Fire.FlueSoot < AutoOilFireman.SootToSand);
    }

    [Fact]
    public void DriftingOrLightWorkWastesNoSand()
    {
        var engine = Sooted(0.6f);
        engine.EngineSteam = 2f;
        engine.Run(600f);
        Assert.Equal(0f, engine.ThrownSand);
    }

    [Fact]
    public void HeWaitsForTheHardestWorkToThrow()
    {
        // Easing off from full work to just over the least he sands at, he
        // holds the sand for a harder pull rather than wasting it at once.
        var engine = Sooted(0.6f);
        engine.Sand = 0f;
        engine.EngineSteam = 12f;
        engine.Run(60f);
        engine.EngineSteam = 4.5f;
        engine.Run(20f);
        engine.Sand = 20f;
        engine.Run(30f);
        var eased = engine.ThrownSand;
        engine.EngineSteam = 12f;
        engine.Run(30f);
        output.WriteLine($"sand {eased:F1} kg eased off, {engine.ThrownSand:F1} kg back at full work");
        Assert.Equal(0f, eased);
        Assert.Equal(AutoOilFireman.SandThrow, engine.ThrownSand, 3);
    }
}
