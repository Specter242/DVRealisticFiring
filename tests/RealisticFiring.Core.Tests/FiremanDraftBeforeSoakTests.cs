using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// With no work or little, over his pressure, he takes the draft off the fire
/// before he soaks its heat up with feed (ZAWADl, 2026-12-11: "the fireman
/// would rather drown the locomotive than kill the draft by shutting the
/// blower and the damper"; tracker #305).
/// </summary>
public class FiremanDraftBeforeSoakTests
{
    private readonly ITestOutputHelper output;

    public FiremanDraftBeforeSoakTests(ITestOutputHelper output) => this.output = output;

    [Theory]
    [InlineData(0f, 14.4f, 40f)]
    [InlineData(0f, 14.7f, 40f)]
    [InlineData(0.1f, 14.6f, 15f)]
    public void HeShutsTheBlowerAndDamperBeforeHeSoaksUpHeat(float work, float pressure, float coal)
    {
        var engine = new Footplate(coal: coal, pressure: pressure, glass: 0.55f);
        engine.Standing = work <= 0f;
        engine.EngineSteam = work * Footplate.FullWorkSteam;
        float highGlass = 0f, early = 0f, soaked = 0f;
        engine.Run(1200f, e =>
        {
            highGlass = Math.Max(highGlass, e.Glass);
            if (e.Fireman.GlassTarget < AutoFireman.GlassSoak - 1e-3f)
                return;
            soaked += Footplate.Dt;
            if ((e.Last.Blower > 0f || e.Last.Damper > AutoFireman.SmokeDamperHigh + 1e-3f) && e.Fire.SootDensity < AutoFireman.BlackSmokeClears
                && e.Last.Door <= AutoFireman.DoorCrack)
                early += Footplate.Dt;
        });
        output.WriteLine($"glass to {highGlass:F2}, soaking {soaked:F0} s, {early:F0} s of it with the draft on; pressure {engine.Pressure:F2}, " +
                         $"fire {engine.Fire.CoalMass:F0} kg, blown off {engine.BlownOff:F1} kg");
        Assert.True(early <= 1f, $"soaked {early:F0} s with the draft on");
        Assert.True(engine.Fire.FireOn);
        Assert.True(engine.BlownOff < 10f, $"blew off {engine.BlownOff:F0} kg");
    }

    [Theory]
    [InlineData(FiremanMode.Road)]
    [InlineData(FiremanMode.Shunting)]
    [InlineData(FiremanMode.KeepAlive)]
    public void StandingOverHisPressureTheBlowerIsShutNotCracked(FiremanMode mode)
    {
        var target = AutoFireman.PressureFor(mode, 15f);
        var engine = new Footplate(mode, coal: 25f, pressure: Math.Min(14.7f, target + 0.5f)) { Standing = true };
        engine.Run(20f);
        Assert.Equal(0f, engine.Last.Blower);
        Assert.True(engine.Last.Damper <= AutoFireman.SmokeDamperHigh, $"damper {engine.Last.Damper:F2}");
        // Under his pressure again, the draft goes back on.
        engine.Pressure = target - 0.3f;
        engine.Run(10f);
        Assert.True(engine.Last.Blower > 0f);
        Assert.True(engine.Last.Damper > 0.9f, $"damper {engine.Last.Damper:F2}");
    }

    [Fact]
    public void StandingLongHeHoldsHisPressureWithoutFillingTheBoiler()
    {
        var engine = new Footplate(coal: 40f, pressure: 14.5f, glass: 0.55f) { Standing = true };
        float high = 0f;
        var changes = 0;
        var blower = -1f;
        engine.Run(3600f, e =>
        {
            high = Math.Max(high, e.Glass);
            if (blower >= 0f && (blower > 0f) != (e.Last.Blower > 0f))
                changes++;
            blower = e.Last.Blower;
        });
        output.WriteLine($"an hour standing: glass to {high:F2}, blower turned {changes} times, pressure {engine.Pressure:F2}, blown off {engine.BlownOff:F1} kg");
        Assert.True(high < 0.7f, $"the glass rose to {high:F2}");
        Assert.True(changes <= 80, $"the blower turned on or off {changes} times");
        Assert.True(engine.BlownOff < 10f);
        Assert.True(engine.Pressure >= engine.Fireman.PressureTarget - 0.5f, $"{engine.Pressure:F2} bar");
    }
}
