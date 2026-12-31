using RealisticStackEffects.Core;
using Xunit;

namespace RealisticStackEffects.Core.Tests;

 public class TwilightTests
{
    [Fact]
    public void LocalLightsFadeInAtDuskAndStayOnInMoonlight()
    {
        Assert.Equal(0f, Twilight.LocalLight(1f));
        Assert.Equal(0.5f, Twilight.LocalLight(0.5f));
        Assert.Equal(1f, Twilight.LocalLight(0f));
        Assert.Equal(0f, Twilight.LocalLight(float.NaN));
    }

    [Fact]
    public void OnlyAnOpenDoorOnALitFireCastsLightOnThePlume()
    {
        Assert.Equal(0f, Twilight.FireDoorLight(false, 1f));
        Assert.Equal(0f, Twilight.FireDoorLight(true, 0f));
        Assert.Equal(0f, Twilight.FireDoorLight(true, float.NaN));
        Assert.Equal(0.5f, Twilight.FireDoorLight(true, 0.125f));
        Assert.Equal(1f, Twilight.FireDoorLight(true, 0.25f));
        Assert.Equal(1f, Twilight.FireDoorLight(true, 1f));
    }

    [Fact]
    public void ByDayTheSunIsWholeOnTheSteam()
    {
        Assert.Equal(1f, Twilight.DirectLight(30f));
        Assert.Equal(1f, Twilight.DirectLight(Twilight.SunWholeBy));
    }

    [Fact]
    public void FromSunsetThroughDuskTheSetSunLightsNoSteam()
    {
        // The capture's dusk: the game's light at a quarter of the day's, the sun down.
        Assert.Equal(0f, Twilight.DirectLight(93f));
        Assert.Equal(0f, Twilight.DirectLight(95.9f));
        Assert.InRange(Twilight.DirectLight(88f), 0.3f, 0.7f);
    }

    [Fact]
    public void ItFadesWithoutAStepAndTheMoonsLightReturns()
    {
        for (var zenith = 80f; zenith < 110f; zenith += 0.25f)
            Assert.True(System.Math.Abs(Twilight.DirectLight(zenith + 0.25f) - Twilight.DirectLight(zenith)) < 0.07f, $"a step at {zenith}");
        Assert.Equal(1f, Twilight.DirectLight(Twilight.MoonBy));
        Assert.Equal(1f, Twilight.DirectLight(150f));
        Assert.Equal(1f, Twilight.DirectLight(float.NaN));
    }
}
