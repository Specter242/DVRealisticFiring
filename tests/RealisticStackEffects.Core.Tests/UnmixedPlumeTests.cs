using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

 public class UnmixedPlumeTests
{
    private static readonly PlumeTuning Tuning = new PlumeTuning();

    // The plume test bed's states (PlumeTestBed.Stacks).
    private static PlumeInputs Bed(float soot, float exhaust) => new PlumeInputs { Soot = soot, ExhaustPressure = exhaust, FireOn = true };

    [Fact]
    public void OnlyASmokyFireWorkedHardLeavesUnmixed()
    {
        Assert.Equal(1f, PlumeModel.UnmixGate(Tuning, Bed(0.6f, 11f)), 3);    // hard and smoky (19)
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.12f, 7f)), 3);    // starting a train
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.08f, 4f)), 3);    // well fired, working
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.15f, 11f)), 3);   // slogging up a grade
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.02f, 0.5f)), 3);  // drifting
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.6f, 0.5f)), 3);   // drifting on a smoky fire: an even haze
        Assert.True(PlumeModel.UnmixGate(Tuning, Bed(0.6f, 4f)) < 0.3f);       // overfired, working light: mostly even black
        Assert.Equal(0f, PlumeModel.UnmixGate(Tuning, Bed(0.6f, 11f) with { FireOn = false }), 3);
    }

    [Fact]
    public void TheGateRisesWithSmokeAndWork()
    {
        var last = -1f;
        foreach (var soot in new[] { 0f, 0.2f, 0.3f, 0.4f, 0.5f, 0.7f })
        {
            var g = PlumeModel.UnmixGate(Tuning, Bed(soot, 11f));
            Assert.InRange(g, last, 1f);
            last = g;
        }
        last = -1f;
        foreach (var exhaust in new[] { 0f, 2f, 3f, 4f, 5f, 6f, 9f })
        {
            var g = PlumeModel.UnmixGate(Tuning, Bed(0.6f, exhaust));
            Assert.InRange(g, last, 1f);
            last = g;
        }
    }

    [Fact]
    public void NoMixLeavesTheTintAsItIs()
    {
        foreach (var tint in new[] { 0f, 0.3f, 0.7f, 1f })
            Assert.Equal(tint, PlumeModel.UnmixedTint(tint, 0f, 1f, 7f), 5);
    }

    [Fact]
    public void ASmokyParcelGoesDarkAndASteamyOneWhite()
    {
        var mixed = PlumeModel.SmokeTint(0.8f);   // about 0.89: what the whole beat shows
        Assert.Equal(1f, PlumeModel.UnmixedTint(mixed, 1f, 0f, 7f), 4);
        Assert.Equal(0f, PlumeModel.UnmixedTint(mixed, -1f, 0f, 7f), 4);
        // Applied after the square root, so it isn't squeezed: half a mix moves it halfway.
        Assert.Equal(mixed * 0.5f, PlumeModel.UnmixedTint(mixed, -0.5f, 0f, 7f), 4);
    }

    [Fact]
    public void ItMixesOutOverTheMixTime()
    {
        var mixed = 0.6f;
        var atLip = PlumeModel.UnmixedTint(mixed, -1f, 0f, 7f);
        var later = PlumeModel.UnmixedTint(mixed, -1f, 7f, 7f);
        var long_ = PlumeModel.UnmixedTint(mixed, -1f, 40f, 7f);
        Assert.True(atLip < later && later < long_);
        Assert.Equal(mixed, long_, 2);
    }
}
