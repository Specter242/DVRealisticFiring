using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class FiremanBoosterTests
{
    // A booster working at low speed, kg/s: with the engine at 40 % work,
    // within what the bench's one injector feeds (4 kg/s).
    private const float Working = 1.2f;

    private readonly ITestOutputHelper output;

    public FiremanBoosterTests(ITestOutputHelper output) => this.output = output;

    private (float LeastPressure, float LeastGlass, float Planned, Footplate Engine) Haul(bool heard)
    {
        var engine = new Footplate { BoosterHeard = heard };
        engine.EngineSteam = 0.4f * Footplate.FullWorkSteam;
        engine.Run(600f);
        output.WriteLine($"before: {engine.Pressure:F2} bar, glass {engine.Glass:F2}");
        engine.BoosterSteam = Working;
        var leastPressure = float.MaxValue;
        var leastGlass = float.MaxValue;
        var planned = 0f;
        engine.Run(900f, e =>
        {
            leastPressure = Math.Min(leastPressure, e.Pressure);
            leastGlass = Math.Min(leastGlass, e.Glass);
            planned = e.Fireman.PlannedSteam;
        });
        output.WriteLine($"heard {heard}: least {leastPressure:F2} bar, glass {leastGlass:F2}, end {engine.Pressure:F2} bar / {engine.Glass:F2}, " +
                         $"target {engine.Fireman.PressureTarget:F2}, planned {planned:F2} kg/s, trim {engine.Fireman.Trim:F2}, coal {engine.Fire.CoalMass:F0} kg, " +
                         $"blower {engine.Blower:F2}, damper {engine.Damper:F2}, door {engine.Door:F2}, air {engine.Air:F2}");
        return (leastPressure, leastGlass, planned, engine);
    }

    [Fact]
    public void HeFiresAndFeedsForTheBoosterCutIn()
    {
        var heard = Haul(true);
        var deaf = Haul(false);

        Assert.True(heard.Planned > deaf.Planned + 0.8f * Working,
            $"planned {heard.Planned:F2} kg/s with the booster heard, {deaf.Planned:F2} without");
        Assert.True(heard.LeastPressure > deaf.LeastPressure, $"{heard.LeastPressure:F2} vs {deaf.LeastPressure:F2} bar");
        // Hearing the harder work with the needle short, he lets the glass
        // down a little to save the pressure, as at any hard work; never low.
        Assert.True(heard.LeastGlass > 0.4f, $"glass down to {heard.LeastGlass:F2}");
        Assert.True(heard.Engine.Pressure > heard.Engine.Fireman.PressureTarget - 1f,
            $"holds his pressure: {heard.Engine.Pressure:F2} of {heard.Engine.Fireman.PressureTarget:F2} bar");
        Assert.InRange(heard.Engine.Glass, 0.35f, 0.9f);
    }

    [Fact]
    public void HeOpensTheWaterValveForTheBoosterAsHeHearsIt()
    {
        float Valve(bool heard)
        {
            var engine = new Footplate { BoosterHeard = heard, InjectorSteam = 0f };
            engine.EngineSteam = 0.4f * Footplate.FullWorkSteam;
            engine.Run(600f);
            var before = engine.InjectorLever;
            engine.BoosterSteam = Working;
            engine.Run(15f);
            output.WriteLine($"heard {heard}: water valve {before:F2} before, {engine.InjectorLever:F2} 15 s after the booster cut in ({engine.Injector.State})");
            return engine.InjectorLever;
        }

        // Before the glass shows it: the feed answers to all the steam drawn.
        Assert.True(Valve(true) > Valve(false) + 0.05f);
    }

    [Fact]
    public void StandingHeKeepsFireForTheBoosterIdling()
    {
        float Planned(float booster)
        {
            var engine = new Footplate(FiremanMode.Shunting) { Standing = true, BoosterSteam = booster, BoosterInGear = false };
            engine.Run(300f);
            return engine.Fireman.PlannedSteam;
        }

        var idle = Planned(0.3f);
        var none = Planned(0f);
        output.WriteLine($"standing: planned {idle:F2} kg/s with the booster idling, {none:F2} without");
        // At least the booster's steam, and the little more he banks with the needle lower.
        Assert.InRange(idle - none, 0.27f, 0.6f);
    }

    [Fact]
    public void TheBoostersExhaustDrawsTheFire()
    {
        float Air(bool toStack)
        {
            var engine = new Footplate { EngineSteam = 0.4f * Footplate.FullWorkSteam, BoosterSteam = Working, BoosterToStack = toStack };
            engine.Run(60f);
            output.WriteLine($"to the stack {toStack}: air {engine.Air:F1} kg/s, {engine.Pressure:F2} bar");
            return engine.Air;
        }

        // As much air for each kg as the cylinders' exhaust draws.
        var piped = Air(true);
        var vented = Air(false);
        Assert.True(piped > vented + 0.8f * Working * Footplate.S282Entrainment, $"{piped:F1} vs {vented:F1} kg/s");
    }

    [Fact]
    public void HeCountsTheBoostersCocksBlowingAsItCutsIn()
    {
        float Planned(float cocks)
        {
            var engine = new Footplate { EngineSteam = 0.4f * Footplate.FullWorkSteam, BoosterSteam = 0.3f + cocks, BoosterCocks = cocks };
            engine.Run(120f);
            return engine.Fireman.PlannedSteam;
        }

        Assert.True(Planned(0.05f) > Planned(0f) + 0.03f);
    }

    [Fact]
    public void OnlyTheCocksSteamStaysOutOfTheStack()
    {
        var spec = new BoosterSpec();
        var working = new BoosterFlow { State = BoosterState.Working, SteamUsed = 1.2f, InletPressure = 15f };
        Assert.Equal(1.2f, Booster.StackSteam(working, spec), 4);
        Assert.Equal(0f, Booster.CockSteam(working, spec), 4);

        var cocks = new BoosterFlow { State = BoosterState.CocksOpen, CocksOpen = true, SteamUsed = 0.3f, InletPressure = 2.4f };
        Assert.Equal(0.3f - spec.CockBlow, Booster.StackSteam(cocks, spec), 4);
        Assert.Equal(spec.CockBlow, Booster.CockSteam(cocks, spec), 4);

        var cut = new BoosterFlow { State = BoosterState.CutOut, SteamUsed = float.NaN };
        Assert.Equal(0f, Booster.StackSteam(cut, spec));
    }

    [Fact]
    public void TheOilFiremanOpensHisValveForTheBooster()
    {
        float Valve(float booster)
        {
            var fire = new OilFire(new FireboxParameters(200f, 100f, 0.6f));
            fire.PrepareFire();
            fire.Restore(true, OilFire.HotBrick, 60f, 0f);
            var man = new AutoOilFireman { Mode = FiremanMode.Road };
            var actions = default(FiremanActions);
            for (var t = 0f; t < 60f; t += Footplate.Dt)
            {
                actions = man.Step(Footplate.Dt, fire, new FiremanReadings
                {
                    Pressure = 13f,
                    SafetyValve = 15f,
                    Work = 0.4f,
                    FullWorkSteam = 6f,
                    Throttle = 0.5f,
                    Cutoff = 0.4f,
                    Glass = 0.6f,
                    GlassMass = 4000f,
                    TenderWater = 20000f,
                    TenderCoal = 10000f,
                    InjectorFullFeed = 4f,
                    InjectorCrack = 0.2f,
                    InjectorStartPressure = 3.5f,
                    BoosterSteam = booster,
                });
                fire.Step(Footplate.Dt, new OilFireInputs
                {
                    FiringValve = actions.FiringValve,
                    Atomizer = actions.Atomizer,
                    Heater = actions.Heater,
                    BoilerPressure = 13f,
                    BoilerTemperature = 190f,
                    AirFlow = 45f,
                    TenderFuel = 10000f,
                    StartupMultiplier = 1f,
                });
            }
            output.WriteLine($"booster {booster:F1} kg/s: planned {man.PlannedSteam:F2} kg/s, valve {actions.FiringValve:F2}");
            return actions.FiringValve;
        }

        Assert.True(Valve(Working) > Valve(0f) + 0.05f);
    }
}
