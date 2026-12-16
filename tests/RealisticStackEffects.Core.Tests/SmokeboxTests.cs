using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

public class SmokeboxTests
{
    [Theory]
    [InlineData(0f, 0.25f, 0.50f)]
    [InlineData(0.22f, 0.21f, 0.20f)] // S060
    [InlineData(0.52f, 0.30f, 0.08f)] // S282
    [InlineData(0.37f, 0.25f, 0.13f)]
    [InlineData(0.10f, 0.15f, 0.20f)]
    [InlineData(0.70f, 0.25f, 0f)]
    [InlineData(null, 0.25f, 0f)]
    public void OnlyAddsMissingDepth(float? lip, float radius, float expected)
    {
        Assert.Equal(expected, Smokebox.Recess(lip, radius, 25f), 5);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(2f)]
    [InlineData(8f)]
    public void SlowFlowHasBoundedExtraTravel(float speed)
    {
        Assert.Equal(Smokebox.MaxTransit, Smokebox.Recess(0f, 0.25f, speed) / speed, 5);
    }

    [Fact]
    public void NoUpwardFlowKeepsTheOriginalSource()
    {
        Assert.Equal(0f, Smokebox.Recess(0f, 0.25f, 0f));
    }
}
