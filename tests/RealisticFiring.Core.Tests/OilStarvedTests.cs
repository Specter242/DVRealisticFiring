using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class OilStarvedTests
{
    private static readonly FireboxParameters Box = new FireboxParameters(200f, 100f, 0.6f);
    private const float Dt = 0.05f;
    private readonly ITestOutputHelper output;
    public OilStarvedTests(ITestOutputHelper output) => this.output = output;

    private static OilFireInputs Inputs(float feed, float exhaust, float atomizer, float excess = 1.3f) => new OilFireInputs
    {
        FiringValve = feed * Box.MaxCombustionRate / (OilFire.MaxFeedFactor * Box.MaxCombustionRate),
        Atomizer = atomizer, AirFlow = feed * Box.MaxCombustionRate * FireModel.StoichiometricAirPerCoal * excess,
        Exhaust = exhaust, BoilerPressure = 15f, BoilerTemperature = 198f, TenderFuel = 1e6f, StartupMultiplier = 1f,
    };

    // A fire burning steadily at this feed, its brick as told.
    private static OilFire Settled(float brick, float feed, float exhaust)
    {
        var fire = new OilFire(Box);
        fire.Restore(true, brick, 60f, 0f);
        for (var t = 0f; t < 8f; t += Dt)
            fire.Step(Dt, Inputs(feed, exhaust, feed));
        return fire;
    }

    // Seconds to go out from the atomizer's shutting, up to ten minutes; heat shares after 2, 10, and 60 s.
    private static (float Out, float[] Heat, float[] Smoke, float Brick, float Gathered) Shut(float brick, float feed, float exhaust)
    {
        var fire = Settled(brick, feed, exhaust);
        var full = fire.Heat;
        var marks = new[] { 2f, 10f, 60f };
        var heat = new float[3];
        var smoke = new float[3];
        var shut = Inputs(feed, exhaust, 0f);
        for (var i = 1; i * Dt <= 600f; i++)
        {
            fire.Step(Dt, shut);
            var m = System.Array.FindIndex(marks, x => System.Math.Abs(x - i * Dt) < Dt / 2);
            if (m >= 0)
            {
                heat[m] = fire.FireOn ? fire.Heat / full : 0f;
                smoke[m] = fire.StackSmoke;
            }
            if (!fire.FireOn)
                return (i * Dt, heat, smoke, fire.BrickTemperature, fire.Vapor + fire.PooledOil);
        }
        return (float.PositiveInfinity, heat, smoke, fire.BrickTemperature, fire.Vapor + fire.PooledOil);
    }

    [Fact]
    public void WorkedHardOnHotBrickItBurnsBadlyTillTheBrickCools()
    {
        var r = Shut(1100f, 0.8f, 0.9f);
        Assert.InRange(r.Out, 60f, 400f);
        Assert.InRange(r.Brick, 700f, 805f);
        Assert.All(r.Heat, h => Assert.InRange(h, 0.05f, 0.5f));
        Assert.True(r.Smoke[1] > 0.9f, "black");
    }

    [Theory]
    [InlineData(0.2f, 0.2f)]
    [InlineData(0.06f, 0.03f)]
    [InlineData(0.06f, 0f)]
    public void LightlyWorkedOrStandingItGoesOutOverSecondsSoonerOnCoolerBrick(float feed, float exhaust)
    {
        var last = float.MaxValue;
        foreach (var brick in new[] { 1100f, 950f, 600f, 200f })
        {
            var r = Shut(brick, feed, exhaust);
            Assert.True(r.Out < last && r.Out < 30f, $"{brick} C: {r.Out} s");
            last = r.Out;
        }
        Assert.True(last < 1f, "cold brick at once");
    }

    [Fact]
    public void NoOilIsBurnedTwiceOrLost()
    {
        foreach (var atomizer in new[] { 0f, 0.05f, 0.2f, 0.3f, 0.5f })
            foreach (var excess in new[] { 0.5f, 1.3f })
                foreach (var brick in new[] { 200f, 700f, 1100f })
                {
                    var fire = Settled(brick, 0.4f, 0.6f);
                    double fed = 0, gone = 0;
                    var before = fire.Vapor + fire.PooledOil;
                    for (var t = 0f; t < 120f; t += Dt)
                    {
                        var vapor = fire.Vapor;
                        fire.Step(Dt, Inputs(0.4f, 0.6f, atomizer, excess));
                        fed += fire.FeedRate * Dt;
                        gone += (fire.BurnRate + fire.SmokedRate + fire.DrainedRate + fire.ClearedRate) * Dt;
                        Assert.Equal(0f, fire.Flareback);
                        if (fire.FireOn)
                            Assert.True(fire.Vapor <= vapor, "no vapor gathers in a box alight");
                    }
                    var left = fire.Vapor + fire.PooledOil - before;
                    Assert.True(System.Math.Abs(fed - gone - left) < 0.01 * fed, $"atomizer {atomizer}, air {excess}, brick {brick}: fed {fed:F2}, gone {gone:F2}, left {left:F2}");
                }
    }

    [Fact]
    public void ReopenedWhileItBurnsItComesBackWithoutAFlareback()
    {
        var fire = Settled(1100f, 0.8f, 0.9f);
        var full = fire.Heat;
        for (var t = 0f; t < 30f; t += Dt)
            fire.Step(Dt, Inputs(0.8f, 0.9f, 0f));
        Assert.True(fire.Starved);
        for (var t = 0f; t < 1f; t += Dt)
        {
            fire.Step(Dt, Inputs(0.8f, 0.9f, 0.8f));
            Assert.Equal(0f, fire.Flareback);
        }
        Assert.True(fire.FireOn && !fire.Starved && fire.Heat > 0.9f * full);
        Assert.True(fire.BrickTemperature < OilFire.HotBrick);
    }

    [Fact]
    public void ALoadedFireNeedsNoNewStateAndAColdOneStillNeedsTheAtomizer()
    {
        var fire = new OilFire(Box);
        fire.Restore(true, 1000f, 60f, 0.1f, 0.2f, 0f);
        fire.Step(Dt, Inputs(0.8f, 0.9f, 0f));
        Assert.True(fire.FireOn);
        fire.Restore(false, 1000f, 60f, 0f);
        for (var t = 0f; t < 10f; t += Dt)
            fire.Step(Dt, Inputs(0.4f, 0.9f, 0f));
        Assert.False(fire.FireOn);
        Assert.True(fire.Vapor > 0f);
        // Drowned and out of oil, at once as before.
        fire.Restore(true, 1100f, 60f, 0f);
        fire.Step(Dt, Inputs(0f, 0.9f, 0f));
        Assert.False(fire.FireOn);
    }

    [Fact]
    public void TheNextStepSaysItBurnsBadlyBeforeItSaysItIsOut()
    {
        var oil = new OilReading { FireOn = true, BoilerPressure = 15f, GlassLevel = 0.6f, OilTemperature = 60f, BrickTemperature = 1000f, FiringValve = 0.4f, FeedRate = 0.5f, StackSmoke = 1f };
        var advice = FiringAdvice.ForOil(oil);
        Assert.Equal(AdviceLevel.Act, advice.Level);
        Assert.StartsWith("Atomizer shut", advice.Text);
        Assert.Contains("before she goes out", advice.Text);
        oil.FireOn = false;
        Assert.Contains("fire out", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void Numbers()
    {
        foreach (var (name, feed, exhaust) in new[] { ("working hard", 0.8f, 0.9f), ("working light", 0.2f, 0.2f), ("drifting", 0.06f, 0.03f), ("standing", 0.06f, 0f) })
            foreach (var brick in new[] { 1100f, 950f, 600f, 200f })
            {
                var r = Shut(brick, feed, exhaust);
                output.WriteLine($"{name}, brick {brick:F0}: out after {r.Out:F1} s; heat at 2/10/60 s {r.Heat[0]:P0} {r.Heat[1]:P0} {r.Heat[2]:P0}; stack {r.Smoke[0]:F2} {r.Smoke[1]:F2} {r.Smoke[2]:F2}; brick {r.Brick:F0}, oil in the box {r.Gathered:F2} kg");
            }
    }
}
