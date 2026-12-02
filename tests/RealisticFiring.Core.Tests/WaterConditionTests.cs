using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>The boiler water in words on the overlay (tracker #121).</summary>
public class WaterConditionTests
{
    [Theory]
    [InlineData(350f, 0f, WaterLook.Fresh)]
    [InlineData(1000f, 0f, WaterLook.LittleDirty)]
    [InlineData(1800f, 0f, WaterLook.Dirty)]
    [InlineData(2300f, 0f, WaterLook.NearFoaming)]
    [InlineData(2600f, 0.01f, WaterLook.NearFoaming)]
    [InlineData(2800f, 0.1f, WaterLook.Foaming)]
    [InlineData(float.NaN, float.NaN, WaterLook.Fresh)]
    public void TheWordFollowsTheWater(float ppm, float foam, WaterLook look) =>
        Assert.Equal(look, new WaterCondition().Read(ppm, foam));

    [Theory]
    [InlineData(WaterCondition.LittleDirtyFrom)]
    [InlineData(WaterCondition.DirtyFrom)]
    [InlineData(WaterCondition.NearFoamingFrom)]
    public void AWordDoesNotFlickerAtItsEdge(float edge)
    {
        var water = new WaterCondition();
        var at = water.Read(edge, 0f);
        for (var i = 0; i < 20; i++)
            Assert.Equal(at, water.Read(edge + (i % 2 == 0 ? -60f : 60f), 0f));
        Assert.True(water.Read(edge - WaterCondition.Hold - 1f, 0f) < at);
    }

    [Fact]
    public void FoamComingAndGoingDoesNotFlicker()
    {
        var water = new WaterCondition();
        Assert.Equal(WaterLook.Foaming, water.Read(2700f, 0.06f));
        Assert.Equal(WaterLook.Foaming, water.Read(2700f, 0.03f));
        Assert.Equal(WaterLook.NearFoaming, water.Read(2700f, 0.01f));
        Assert.Equal(WaterLook.NearFoaming, water.Read(2700f, 0.03f));
    }

    [Fact]
    public void AWashoutReadsFreshAtOnceAndNoWordGivesAFigure()
    {
        var water = new WaterCondition();
        water.Read(2700f, 0.5f);
        Assert.Equal(WaterLook.Fresh, water.Read(350f, 0f));
        foreach (WaterLook look in System.Enum.GetValues(typeof(WaterLook)))
            Assert.DoesNotContain(WaterCondition.Words(look), char.IsDigit);
    }
}
