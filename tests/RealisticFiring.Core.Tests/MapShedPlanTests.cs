using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RealisticFiring.Core.Tests;

public class MapShedPlanTests
{
    private static List<(float X, float Z)> Straight(float x, float z, float angle, float length) => Enumerable.Range(0, (int)length + 1)
        .Select(i => (x + i * MathF.Sin(angle), z + i * MathF.Cos(angle))).ToList();

    [Fact]
    public void ALoneTracksStandsStandWhereWantedOnItsRight()
    {
        var taken = new List<(float X, float Z, float Radius)>();
        var at = MapShedPlan.Stands(Straight(0f, 0f, 0f, 50f), false, 22f, 1, null, taken);
        Assert.Equal((22f, 2.7f, 4.8f), (at!.Value.Along, at.Value.Aside, at.Value.Water));
        Assert.Equal(6, taken.Count);
        Assert.All(taken, p => Assert.True(p.X - p.Radius >= MapShedPlan.TrackClearance));
    }

    [Fact]
    public void FromItsFarEndItsRightIsTheOtherSide()
    {
        var taken = new List<(float X, float Z, float Radius)>();
        Assert.NotNull(MapShedPlan.Stands(Straight(0f, 0f, 0f, 50f), true, 22f, 1, null, taken));
        Assert.All(taken, p => Assert.True(p.X < 0f));
        Assert.Contains(taken, p => MathF.Abs(p.Z - 28f) < 0.01f);
    }

    [Fact]
    public void ATrackCloseOnTheRightPutsThemOnTheLeft()
    {
        var at = MapShedPlan.Stands(Straight(0f, 0f, 0f, 50f), false, 22f, 1, new[] { Straight(5f, 0f, 0f, 50f) }, null);
        Assert.True(at!.Value.Aside < 0f);
    }

    [Fact]
    public void HemmedInThereIsNoPlace() =>
        Assert.Null(MapShedPlan.Stands(Straight(0f, 0f, 0f, 50f), false, 22f, 1,
            new[] { Straight(4.5f, 0f, 0f, 50f), Straight(-4.5f, 0f, 0f, 50f) }, null));

    [Fact]
    public void ARoundhousesStallsEachGetTheirOwnClearOfTheOthers()
    {
        // Bryson City's: five 45 m stalls 11.25 degrees apart off a 12 m deck.
        var stalls = Enumerable.Range(0, 5).Select(i => i * 11.25f * MathF.PI / 180f)
            .Select(a => Straight(12f * MathF.Sin(a), 12f * MathF.Cos(a), a, 45f)).ToList();
        var taken = new List<(float X, float Z, float Radius)>();
        foreach (var stall in stalls)
            Assert.NotNull(MapShedPlan.Stands(stall, false, 20f, 1, stalls.Where(s => s != stall), taken));
        Assert.All(taken, p => Assert.All(stalls, s => Assert.True(SupplyPlan.DistanceToLine(p.X, p.Z, s) >= p.Radius + MapShedPlan.TrackClearance - 1e-3f)));
    }

    [Fact]
    public void AStationsPlaceAlongItsTrackIsFound()
    {
        var (along, off) = MapShedPlan.Nearest(Straight(0f, 0f, 0f, 50f), 1.5f, 30f);
        Assert.Equal(30f, along, 3);
        Assert.Equal(1.5f, off, 3);
    }
}
