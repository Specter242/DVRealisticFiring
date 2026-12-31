using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

public class CabDisplacementTests
{
    [Fact]
    public void Loaded_cab_wins_when_the_teleport_point_moves_first()
    {
        var stock = (0f, 0f, 0f);
        Assert.Equal(stock, CabDisplacement.Of(stock, stock, (0f, 0f, 1.23f), stock));
        Assert.Equal((0f, 0f, -0.9f), CabDisplacement.Of((0f, 0f, -0.9f), stock, stock, stock));
    }

    [Fact]
    public void Unloaded_cab_uses_the_teleport_point_relative_to_its_prefab()
    {
        var stock = (1.1f, 1.37f, -0.59f);
        var moved = CabDisplacement.Of(null, null, (1.1f, 1.37f, 0.64f), stock);
        Assert.Equal(1.23f, moved.Z, 4);
        Assert.Equal((0f, 0f, 0f), CabDisplacement.Of(null, null, stock, null));
        Assert.Equal((0f, 0f, 0f), CabDisplacement.Of(null, null, (1.1f, 1.37f, -0.5895f), stock));
    }
}
