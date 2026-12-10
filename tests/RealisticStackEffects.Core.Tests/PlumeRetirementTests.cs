using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

public class PlumeRetirementTests
{
    [Fact]
    public void CrossingInvisibleStartsACompleteFadeInsteadOfRemovingTheParcel()
    {
        var life = new PlumeRetirement();
        Assert.False(PlumeRetirement.ShouldRetire(3f, .4f, .02f, .01f, true, true));
        Assert.Equal(1f, life.Fade(3f, false, .75f));
        Assert.True(PlumeRetirement.ShouldRetire(3.1f, .4f, .009f, .01f, true, true));
        Assert.Equal(1f, life.Fade(3.1f, true, .75f));
        Assert.InRange(life.Fade(3.475f, true, .75f), .249f, .251f);
        Assert.True(life.Fade(3.8f, true, .75f) > 0f);
        Assert.Equal(0f, life.Fade(3.86f, true, .75f));
        Assert.Equal(0f, life.Fade(4f, false, .75f));
    }

    [Fact]
    public void SteamStillFormingAndNewParticlesAreProtectedFromFaintnessRetirement()
    {
        Assert.False(PlumeRetirement.ShouldRetire(2f, .4f, 0f, .01f, false, true));
        Assert.False(PlumeRetirement.ShouldRetire(.1f, .4f, 0f, .01f, true, true));
        Assert.True(PlumeRetirement.ShouldRetire(2f, .4f, .5f, .01f, false, false));
        // A user faintness threshold below the physical cutoff still fades.
        Assert.True(PlumeRetirement.ShouldRetire(2f, .4f, .001f, 0f, true, true));
    }

    [Fact]
    public void TheRetirementFadeEasesInAndOut()
    {
        var life = new PlumeRetirement();
        Assert.Equal(1f, life.Fade(0f, true, 1.5f));
        // No step at its start: a tenth of the way in it has barely moved.
        Assert.InRange(life.Fade(.15f, true, 1.5f), .94f, 1f);
        Assert.InRange(life.Fade(.75f, true, 1.5f), .249f, .251f);
        // Nor at its end: a tenth from the end it is all but gone.
        Assert.InRange(life.Fade(1.35f, true, 1.5f), 0f, .001f);
        Assert.Equal(0f, life.Fade(1.5f, true, 1.5f));
    }

    [Fact]
    public void AThinningParcelHasFadedByTheTimeItRetires()
    {
        Assert.Equal(1f, PlumeRetirement.Tail(.5f, .01f));
        Assert.Equal(1f, PlumeRetirement.Tail(.02f, .01f));
        Assert.InRange(PlumeRetirement.Tail(.015f, .01f), .49f, .51f);
        Assert.Equal(0f, PlumeRetirement.Tail(.01f, .01f));
        Assert.Equal(0f, PlumeRetirement.Tail(.005f, .01f));
        // Below the physical limit a user's lower faintness changes nothing; a higher one moves the tail up.
        Assert.Equal(PlumeRetirement.Tail(.015f, 0f), PlumeRetirement.Tail(.015f, .01f));
        Assert.InRange(PlumeRetirement.Tail(.075f, .05f), .49f, .51f);
        // Every alpha the tail gives falls as the plume thins.
        var last = 1f;
        for (var o = .03f; o >= .009f; o -= .0005f)
        {
            var t = PlumeRetirement.Tail(o, .01f);
            Assert.True(t <= last);
            last = t;
        }
    }
}
