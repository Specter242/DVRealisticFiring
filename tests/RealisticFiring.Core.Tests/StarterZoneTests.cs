using Xunit;
namespace RealisticFiring.Core.Tests;

public class StarterZoneTests
{
    private static FireModel Fire() => new FireModel(StarterTimingReport.S282);

    [Fact] public void TheFirstWoodGoesUnderTheDoor()
    {
        Assert.Equal(GrateZone.UnderDoor, FireModel.StarterHome);
        Assert.Equal(FireModel.StarterHome, Fire().StarterZone());
    }

    [Fact] public void MoreWoodJoinsTheWoodAlreadyLaid()
    {
        var f = Fire();
        for (var i = 0; i < 5; i++)
            f.AddWood(StarterFuel.PieceMass, f.StarterZone());
        Assert.Equal(GrateZone.UnderDoor, f.StarterZone());
        Assert.Equal(5 * StarterFuel.PieceMass, f.Starters[(int)GrateZone.UnderDoor].Mass, 3);
        for (var z = 0; z < GrateLayout.ZoneCount; z++)
            if (z != (int)GrateZone.UnderDoor)
                Assert.Equal(0f, f.Starters[z].Mass);
    }

    [Fact] public void AnOlderSavesPileIsWhereMoreWoodGoes()
    {
        // A save from before #186 may hold its wood in an aimed zone: the next pieces join it there.
        var f = Fire();
        f.AddWood(StarterFuel.PieceMass, GrateZone.FrontLeft);
        Assert.Equal(GrateZone.FrontLeft, f.StarterZone());
    }

    [Fact] public void ARagGoesOntoTheWood()
    {
        var f = Fire();
        f.AddWood(StarterFuel.PieceMass, f.StarterZone());
        Assert.True(f.AddRag(0.05f, true, f.StarterZone()));
        Assert.True(f.Starters[(int)GrateZone.UnderDoor].Mass > StarterFuel.PieceMass);
    }
}
