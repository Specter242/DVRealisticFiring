using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// A copied cab part keeps no material another mod lent it (#167): DVSeasons' snow variants are told by their
/// name or their shader, and the cab's own materials are left alone.
/// </summary>
public class LoanedMaterialTests
{
    [Theory]
    [InlineData("LocoS060_Interior [DVSeasons native snow]", "Hidden/DVSeasons/SnowVehicleStandard")]
    [InlineData("LocoS060_Interior [DVSeasons native snow]", null)]
    [InlineData("renamed", "Hidden/DVSeasons/SnowVehicleStandard")]
    public void ASnowVariantIsLoaned(string name, string? shader) => Assert.True(LoanedMaterial.IsLoaned(name, shader));

    [Theory]
    [InlineData("LocoS060_Interior", "Standard")]
    [InlineData("LabelBlack", "TextMeshPro/Distance Field")]
    [InlineData(null, null)]
    public void TheCabsOwnAreNot(string? name, string? shader) => Assert.False(LoanedMaterial.IsLoaned(name, shader));

    [Fact]
    public void ItsOriginalNameHasNoSuffix()
    {
        Assert.Equal("LocoS282A_Interior", LoanedMaterial.OriginalName("LocoS282A_Interior [DVSeasons native snow]"));
        Assert.Equal("LocoS282A_Interior", LoanedMaterial.OriginalName("LocoS282A_Interior"));
    }
}
