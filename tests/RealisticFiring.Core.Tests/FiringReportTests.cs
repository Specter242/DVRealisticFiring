namespace RealisticFiring.Core.Tests;

/// <summary>The firing report's one tip, from the worst figure, and what it says is left for the next crew.</summary>
public class FiringReportTests
{
    // Ten kilometers in half an hour, well fired.
    private static FiringRunState Good() => new FiringRunState
    {
        Any = true, Distance = 10000, Seconds = 1800, Fuel = 800, Water = 5000, ValveSteam = 10, SmokeSeconds = 30, LevelRead = true, LowestLevel = 0.8f,
    };

    private static FiringTip Tip(FiringRunState run, float glass = 0.6f, FiringFaults faults = default) => FiringReport.Tip(run, glass, faults);

    [Fact]
    public void AGoodRunIsSaidToBeOne()
    {
        Assert.Equal(FiringTip.Good, Tip(Good()));
        Assert.Equal(FiringTip.Good, Tip(Good(), float.NaN));
        Assert.Equal(AdviceLevel.Ok, FiringReport.Say(FiringTip.Good, 0.6f, false).Level);
        Assert.Null(FiringReport.Left(default));
    }

    [Fact]
    public void AShortRunIsNotJudged()
    {
        var run = Good();
        run.Distance = FiringReport.JudgedFrom - 1;
        Assert.Equal(FiringTip.TooShort, Tip(run, 0f, new FiringFaults { Clinker = true }));
    }

    [Fact]
    public void LowWaterOutranksTheRest()
    {
        var run = Good();
        run.ValveSteam = 4000;
        run.SmokeSeconds = 1800;
        var faults = new FiringFaults { Clinker = true, Ashpan = 1f, Leaks = 1f };
        Assert.Equal(FiringTip.WaterLost, Tip(run, 0f, faults));
        Assert.Equal(FiringTip.LowWater, Tip(run, 0.2f, faults));
        Assert.Contains("20%", FiringReport.Say(FiringTip.LowWater, 0.2f, false).Text);
        Assert.Equal(AdviceLevel.Act, FiringReport.Say(FiringTip.WaterLost, 0f, false).Level);
    }

    [Fact]
    public void TheWorseOfValvesAndSmokeIsTheTip()
    {
        var run = Good();
        run.ValveSteam = 5000 * 0.025;
        Assert.Equal(FiringTip.SafetyValves, Tip(run));
        run.SmokeSeconds = 1800 * 0.12;
        Assert.Equal(FiringTip.Smoke, Tip(run));
        run.ValveSteam = 5000 * 0.05;
        Assert.Equal(FiringTip.SafetyValves, Tip(run));
    }

    [Fact]
    public void ALittleOverAShortRunIsNoFault()
    {
        var run = new FiringRunState { Any = true, Distance = 600, Seconds = 120, Water = 100, ValveSteam = 15, SmokeSeconds = 50 };
        Assert.Equal(FiringTip.Good, Tip(run));
    }

    [Theory]
    [InlineData(FiringTip.Clinker, "clinker")]
    [InlineData(FiringTip.Ashpan, "ashpan 60% full")]
    [InlineData(FiringTip.Soot, "sooted tubes")]
    [InlineData(FiringTip.Scale, "scale")]
    [InlineData(FiringTip.GlassChoke, "choked glass")]
    [InlineData(FiringTip.Leaks, "leaking tubes")]
    public void EachFaultIsLeftAndIsTheTipWithNothingWorse(FiringTip tip, string left)
    {
        var faults = new FiringFaults
        {
            Clinker = tip == FiringTip.Clinker,
            Ashpan = tip == FiringTip.Ashpan ? 0.6f : 0f,
            Soot = tip == FiringTip.Soot ? 0.08f : 0f,
            Scale = tip == FiringTip.Scale ? 0.08f : 0f,
            GlassChoke = tip == FiringTip.GlassChoke ? 0.4f : 0f,
            Leaks = tip == FiringTip.Leaks ? 0.1f : 0f,
        };
        Assert.Equal(left, FiringReport.Left(faults));
        Assert.Equal(tip, Tip(Good(), 0.6f, faults));
    }

    [Fact]
    public void AnOilBurnerHasNoAshpanOrClinker()
    {
        var faults = new FiringFaults { Oil = true, Clinker = true, Ashpan = 1f };
        Assert.Null(FiringReport.Left(faults));
        Assert.Equal(FiringTip.Good, Tip(Good(), 0.6f, faults));
        faults.Soot = 0.5f;
        Assert.Equal("sooted flues", FiringReport.Left(faults));
        Assert.Equal(FiringTip.Soot, Tip(Good(), 0.6f, faults));
    }

    [Fact]
    public void EveryFaultIsNamedInOneLine() =>
        Assert.Equal("clinker, ashpan 100% full, sooted tubes, scale, choked glass, leaking tubes", FiringReport.Left(new FiringFaults
        {
            Clinker = true, Ashpan = 1f, Soot = 0.1f, Scale = 0.1f, GlassChoke = 1f, Leaks = 1f,
        }));

    [Fact]
    public void EveryTipIsShortAndPlainForBothFuels()
    {
        foreach (FiringTip tip in Enum.GetValues(typeof(FiringTip)))
            foreach (var oil in new[] { false, true })
            {
                var text = FiringReport.Say(tip, 0.2f, oil).Text;
                Assert.EndsWith(".", text);
                // Two or three lines of the tablet's advice box.
                Assert.InRange(text.Length, 10, 130);
                Assert.DoesNotContain("\u2014", text);
            }
    }
}
