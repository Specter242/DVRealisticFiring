namespace RealisticFiring.Core.Tests;

public class HeardCindersTests
{
    [Fact] public void AShakeHeardBeforeAnythingIsTakenIsKept()
    {
        var heard = new HeardCinders();
        Assert.False(heard.Any);
        Assert.True(heard.Hear(5f, 100.0));
        Assert.True(heard.Hear(5.4f, 100.25));
        Assert.True(heard.Any);
        Assert.Equal(0.4f, heard.Take(), 4);
        Assert.Equal(0f, heard.Take());
    }

    [Fact] public void TheFirstCountAndTheFirstAfterAGapAreNoShake()
    {
        var heard = new HeardCinders();
        heard.Hear(5f, 100.0);
        Assert.Equal(0f, heard.Take());
        heard.Hear(9f, 100.0 + HeardCinders.Gap + 0.01);
        Assert.Equal(0f, heard.Take());
        Assert.Equal(9f, heard.Count);
        heard.Hear(9.3f, 100.0 + 2 * HeardCinders.Gap);
        Assert.Equal(0.3f, heard.Take(), 4);
    }

    [Fact] public void AShakeHeardBeforeAGapAndOneAfterItAreBothKept()
    {
        var heard = new HeardCinders();
        heard.Hear(1f, 0.0);
        heard.Hear(1.2f, 0.25);
        heard.Hear(7f, 60.0);
        heard.Hear(7.1f, 60.25);
        Assert.Equal(0.3f, heard.Take(), 4);
    }

    [Fact] public void ALowerCountIsAnOlderOneAndAddsNothingTwice()
    {
        var heard = new HeardCinders();
        heard.Hear(5f, 0.0);
        heard.Hear(5.4f, 0.25);
        heard.Hear(5f, 0.5);
        heard.Hear(5.4f, 0.75);
        Assert.Equal(5.4f, heard.Count);
        Assert.Equal(0.4f, heard.Take(), 4);
        // After a gap a lower one is where the count stands.
        heard.Hear(2f, 10.0);
        heard.Hear(2.5f, 10.25);
        Assert.Equal(0.5f, heard.Take(), 4);
    }

    [Fact] public void OneThatIsNoMassIsNotHeard()
    {
        var heard = new HeardCinders();
        foreach (var bad in new[] { float.NaN, float.PositiveInfinity, -1f })
            Assert.False(heard.Hear(bad, 0.0));
        Assert.False(heard.Any);
        heard.Hear(1f, 0.0);
        // Nor does it keep a gap from being one.
        heard.Hear(float.NaN, 1.9);
        heard.Hear(2f, 2.5);
        Assert.Equal(0f, heard.Take());
    }
}
