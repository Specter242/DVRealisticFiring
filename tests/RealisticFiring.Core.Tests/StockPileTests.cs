using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

public class StockPileTests
{
    // The Hudson's and the S484-840's slabs, and the same measured with the
    // box empty, through a pivot scaled to nothing.
    [Theory]
    [InlineData(0.429f, 0.515f)]
    [InlineData(0.236f, 0.318f)]
    [InlineData(0f, 0f)]
    public void APileGrownFromNothingLiesAtItsPivotWhateverWasMeasured(float foot, float top) =>
        Assert.Equal((0f, 0f), StockPile.Extent(0f, foot, top));

    [Fact]
    public void AnyOtherPileIsAsMeasured() =>
        Assert.Equal((-0.1f, 0.2f), StockPile.Extent(0.4f, -0.1f, 0.2f));
}
