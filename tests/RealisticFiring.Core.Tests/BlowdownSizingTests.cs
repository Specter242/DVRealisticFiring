using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

 public class BlowdownSizingTests
{
    private const float S282Glass = 4920f;
    private const float EightFGlass = 2410f;
    private const float S060Glass = 674f;
    private const float Jk3Glass = 828f;

    [Fact]
    public void TheGamesHundredKgASecondEmptiedTheS282And8FGlassesTooFast()
    {
        Assert.False(BlowdownSizing.InBand(100f, S282Glass));
        Assert.False(BlowdownSizing.InBand(100f, EightFGlass));
        Assert.InRange(BlowdownSizing.GlassShareASecond(100f, S282Glass), 0.02f, 0.021f);
        Assert.InRange(BlowdownSizing.GlassShareASecond(100f, EightFGlass), 0.041f, 0.042f);
        // The guide's three seconds open took 6 % of the S282's glass and 12 % of the 8F's.
        Assert.InRange(BlowdownSizing.BurstShare(100f, S282Glass, 3f), 0.06f, 0.062f);
        Assert.InRange(BlowdownSizing.BurstShare(100f, EightFGlass, 3f), 0.124f, 0.125f);
    }

    [Theory]
    [InlineData(60f, S282Glass)]
    [InlineData(30f, EightFGlass)]
    public void TheFittedRatesTakeAboutOneAndAFifthPercentASecond(float rate, float glass)
    {
        Assert.True(BlowdownSizing.InBand(rate, glass));
        Assert.InRange(BlowdownSizing.GlassShareASecond(rate, glass), 0.0120f, 0.0125f);
        // So the manuals' three seconds open costs under 4 % of the glass on both.
        Assert.InRange(BlowdownSizing.BurstShare(rate, glass, 3f), 0.036f, 0.038f);
    }

    [Fact]
    public void TheBandIsTheApprovedOne()
    {
        // Option b's ranges (S282 50 to 75 kg/s, 8F 24 to 36 kg/s) are the band's ends, rounded.
        Assert.True(BlowdownSizing.InBand(50f, S282Glass) && BlowdownSizing.InBand(73f, S282Glass));
        Assert.False(BlowdownSizing.InBand(48f, S282Glass) || BlowdownSizing.InBand(75f, S282Glass));
        Assert.True(BlowdownSizing.InBand(24.5f, EightFGlass) && BlowdownSizing.InBand(36f, EightFGlass));
        Assert.False(BlowdownSizing.InBand(24f, EightFGlass) || BlowdownSizing.InBand(37f, EightFGlass));
    }

    [Fact]
    public void TheSmallEnginesStayGentlerThanTheBand()
    {
        // Their makers' 5 kg/s, kept: under 1 % a second.
        Assert.InRange(BlowdownSizing.GlassShareASecond(5f, S060Glass), 0.0074f, 0.0075f);
        Assert.InRange(BlowdownSizing.GlassShareASecond(5f, Jk3Glass), 0.006f, 0.0061f);
        Assert.False(BlowdownSizing.InBand(5f, S060Glass));
        Assert.False(BlowdownSizing.InBand(5f, Jk3Glass));
    }

    [Fact]
    public void AnEmptyOrUnmeasuredGlassHasNoShare()
    {
        Assert.True(float.IsNaN(BlowdownSizing.GlassShareASecond(60f, 0f)));
        Assert.True(float.IsNaN(BlowdownSizing.GlassShareASecond(60f, float.PositiveInfinity)));
        Assert.True(float.IsNaN(BlowdownSizing.GlassShareASecond(-1f, S282Glass)));
        Assert.False(BlowdownSizing.InBand(60f, 0f));
        Assert.Equal(0f, BlowdownSizing.BurstShare(60f, S282Glass, -2f));
    }
}
