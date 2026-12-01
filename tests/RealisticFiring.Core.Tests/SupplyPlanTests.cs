using System.Collections.Generic;
using System.Linq;
using Xunit;
namespace RealisticFiring.Core.Tests;

public class SupplyPlanTests
{
    private static SupplyPlan.Candidate Shed(string area, string name, float x, float z = 0f) => new SupplyPlan.Candidate(area, name, true, x, z);
    private static SupplyPlan.Candidate Spawn(string area, string name, float x, float z = 0f) => new SupplyPlan.Candidate(area, name, false, x, z);

    [Fact] public void AShedComesBeforeTheSpawnTracksInItsStalls()
    {
        // Harbor: the roundhouse's repair stall, and two steam spawn stalls beside it.
        var chosen = SupplyPlan.Choose(new[]
        {
            Spawn("HB", "spawn [Y]_[HB]_[T1-02-P]", 10f),
            Spawn("HB", "spawn [Y]_[HB]_[T1-05-P]", 25f),
            Shed("HB", "shed T_HB_1", 0f),
        });
        Assert.Equal(new[] { "shed T_HB_1" }, chosen.Select(c => c.Name));
    }

    [Fact] public void AFarSpawnTrackIsASecondPlaceInItsYard()
    {
        // Machine Factory: the roundhouse, its stalls, and the yard's A-01-P well away.
        var chosen = SupplyPlan.Choose(new[]
        {
            Shed("MF", "shed T_MF_1", 0f),
            Spawn("MF", "spawn [Y]_[MF]_[T1-02-P]", 12f),
            Spawn("MF", "spawn [Y]_[MF]_[A-01-P]", 400f),
        });
        Assert.Equal(new[] { "shed T_MF_1", "spawn [Y]_[MF]_[A-01-P]" }, chosen.Select(c => c.Name));
    }

    [Fact] public void NoYardGetsMoreThanTwo()
    {
        var chosen = SupplyPlan.Choose(new[]
        {
            Shed("SM", "shed T_SM_1", 0f),
            Shed("SM", "shop SM-A-02-P at 26.3", 300f),
            Spawn("SM", "spawn [Y]_[SM]_[A-09-P]", 800f),
        });
        Assert.Equal(2, chosen.Count);
        Assert.All(chosen, c => Assert.True(c.Shed));
    }

    [Fact] public void EachYardWithOnlyASpawnTrackGetsOne()
    {
        var chosen = SupplyPlan.Choose(new[]
        {
            Spawn("CME", "spawn [Y]_[CME]_[A-01-P]", 0f),
            Spawn("FRC", "spawn [Y]_[FRC]_[A-01-P]", 5000f),
            Spawn("FRS", "spawn [Y]_[FRS]_[A-01-P]", 9000f),
        });
        Assert.Equal(3, chosen.Count);
    }

    [Fact] public void PlacesCloseTogetherAcrossYardsAreOnePlace()
    {
        var chosen = SupplyPlan.Choose(new[]
        {
            Spawn("A", "spawn a", 0f),
            Spawn("B", "spawn b", 60f),
        });
        Assert.Single(chosen);
    }

    [Fact] public void TheChoiceDoesNotDependOnTheOrderFound()
    {
        var places = new[]
        {
            Spawn("MF", "spawn [Y]_[MF]_[A-01-P]", 400f),
            Spawn("MF", "spawn [Y]_[MF]_[T1-04-P]", 30f),
            Shed("MF", "shed T_MF_1", 0f),
            Spawn("IMW", "spawn [Y]_[IMW]_[T1-01-P]", 3000f),
            Shed("IMW", "shed T_IMW_1", 3010f),
        };
        var once = SupplyPlan.Choose(places).Select(c => c.Name).ToList();
        var again = SupplyPlan.Choose(places.Reverse()).Select(c => c.Name).ToList();
        Assert.Equal(once, again);
        Assert.Equal(new[] { "shed T_IMW_1", "shed T_MF_1", "spawn [Y]_[MF]_[A-01-P]" }, once);
    }

    [Fact] public void ACandidateFoundTwiceIsTakenOnce()
    {
        var chosen = SupplyPlan.Choose(new[] { Spawn("FM", "spawn x", 0f), Spawn("FM", "spawn x", 500f) });
        Assert.Single(chosen);
    }

    [Fact] public void ABrokenPositionIsPassedBy()
    {
        var chosen = SupplyPlan.Choose(new[] { Spawn("FM", "spawn nan", float.NaN), Spawn("FM", "spawn ok", 0f) });
        Assert.Equal(new[] { "spawn ok" }, chosen.Select(c => c.Name));
        Assert.Empty(SupplyPlan.Choose(null));
    }

    [Fact] public void SpotsTryThePreferredSideFirstAndStayClearOfTheirOwnTrack()
    {
        var spots = SupplyPlan.Spots(-1).ToList();
        Assert.Equal(0f, spots[0].Along);
        Assert.Equal(-1, spots[0].Side);
        Assert.Contains(spots, s => s.Along == 0f && s.Side == 1);
        Assert.All(spots, s => Assert.True(SupplyPlan.ClearOfOwnTrack(s.Aside), s.ToString()));
        Assert.Equal(spots.Count, spots.Select(s => (s.Along, s.Side, s.Aside)).Distinct().Count());
    }

    [Fact] public void InsideAYardTheSpotsReachPastTheNeighbouringTracks()
    {
        // A spawn track with two neighbours each side, 4.5 m apart: the
        // first clear spot is past the outermost.
        var tracks = new[] { -9f, -4.5f, 4.5f, 9f }
            .Select(x => (IReadOnlyList<(float X, float Z)>)new List<(float X, float Z)> { (x, -100f), (x, 100f) }).ToList();
        var spots = SupplyPlan.Spots(1).ToList();
        var firstClear = spots.FindIndex(s => SupplyPlan.ClearOfTracks(s.Side * s.Aside, s.Along, tracks));
        Assert.True(firstClear >= 0);
        Assert.True(spots[firstClear].Aside >= 9f + SupplyPlan.TrackClearance + SupplyPlan.HalfAlong);
        Assert.Equal(0f, spots[firstClear].Along);
        // Every near spot comes before any far one.
        var lastNear = spots.FindLastIndex(s => s.Aside < 5f);
        var firstFar = spots.FindIndex(s => s.Aside >= 5f);
        Assert.True(lastNear < firstFar);
    }

    [Fact] public void AFootprintBetweenYardTracksIsNotClear()
    {
        // Tracks 4.5 m apart: the gap's middle is 2.25 m from each.
        var neighbour = new List<(float X, float Z)> { (4.5f, -50f), (4.5f, 50f) };
        Assert.False(SupplyPlan.ClearOfTracks(2.25f, 0f, new[] { neighbour }));
        // Past the yard's edge, with nothing beyond, it is.
        Assert.True(SupplyPlan.ClearOfTracks(-3.0f, 0f, new[] { neighbour }));
    }

    [Fact] public void AGenericSpawnTrackTakesItsYardFromItsName()
    {
        Assert.Equal("CMS", SupplyPlan.YardInTrackName("[Y]_[CMS]_[P1]"));
        Assert.Equal("CP", SupplyPlan.YardInTrackName("[Y]_[CP]_[P1]"));
        Assert.Equal("HB", SupplyPlan.YardInTrackName("[Y]_[HB]_[T1-02-P]"));
        Assert.Null(SupplyPlan.YardInTrackName("#Y-#S-180-#T"));
        Assert.Null(SupplyPlan.YardInTrackName("[Y]_[]_[P1]"));
        Assert.Null(SupplyPlan.YardInTrackName(null));
        // Four such tracks in four yards are four places, not two in one.
        var chosen = SupplyPlan.Choose(new[] { "CMS", "CP", "CS", "OR" }
            .Select((y, i) => Spawn(SupplyPlan.YardInTrackName($"[Y]_[{y}]_[P1]"), $"spawn [Y]_[{y}]_[P1]", i * 1000f)));
        Assert.Equal(4, chosen.Count);
    }

    [Fact] public void TheHostStocksAPlaceAtTheSpotAGuestFoundBesideIt()
    {
        // The far spot 12 m along and 15 m aside, the guest 40 m off.
        Assert.True(SupplyPlan.AcceptsGuestSpot(1000f, 2000f, 1012f, 2015f, 1050f, 2030f, 150f));
        // Beside a shed's stands, a little farther out.
        Assert.True(SupplyPlan.AcceptsGuestSpot(0f, 0f, 0f, 28f, 0f, 0f, 150f));
    }

    [Fact] public void AGuestSpotAwayFromThePlaceOrFromTheGuestIsRefused()
    {
        // Another yard's spot under this place's name.
        Assert.False(SupplyPlan.AcceptsGuestSpot(0f, 0f, 400f, 0f, 400f, 0f, 150f));
        // A guest asking from far beyond where they could see it.
        Assert.False(SupplyPlan.AcceptsGuestSpot(0f, 0f, 5f, 5f, 600f, 0f, 150f));
        // Within the range and its slack, still taken.
        Assert.True(SupplyPlan.AcceptsGuestSpot(0f, 0f, 5f, 0f, 5f + 150f + SupplyPlan.GuestRangeSlack - 1f, 0f, 150f));
    }

    [Fact] public void AGuestSpotThatIsNoNumberIsRefused()
    {
        Assert.False(SupplyPlan.AcceptsGuestSpot(0f, 0f, float.NaN, 0f, 0f, 0f, 150f));
        Assert.False(SupplyPlan.AcceptsGuestSpot(0f, 0f, 0f, float.PositiveInfinity, 0f, 0f, 150f));
        Assert.False(SupplyPlan.AcceptsGuestSpot(0f, 0f, 0f, 0f, float.NaN, 0f, 150f));
    }

    [Fact] public void DistanceToALineMeasuresToItsSegmentsNotOnlyItsPoints()
    {
        // Points 40 m apart; the footprint sits beside the segment's middle.
        var line = new List<(float X, float Z)> { (0f, -20f), (0f, 20f) };
        Assert.Equal(3f, SupplyPlan.DistanceToLine(3f, 0f, line), 3);
        Assert.Equal(5f, SupplyPlan.DistanceToLine(3f, 24f, line), 3);
        Assert.True(float.IsPositiveInfinity(SupplyPlan.DistanceToLine(0f, 0f, new List<(float X, float Z)>())));
    }

    [Fact] public void ACrateSetDownBySupplyPlaceIsRefilled()
    {
        // At the spot, beside it where the tin stands, and just inside the reach.
        Assert.True(SupplyPlan.Refills(0f, 0.3f, 0f, held: false));
        Assert.True(SupplyPlan.Refills(0f, 0.3f, 0.8f, held: false));
        Assert.True(SupplyPlan.Refills(1.4f, 0.2f, -1.3f, held: false));
    }

    [Fact] public void ACrateHeldOrAwayFromTheSpotIsNotRefilled()
    {
        // Carried past the place, in a player's hand.
        Assert.False(SupplyPlan.Refills(0f, 0.3f, 0f, held: true));
        // Set down a few steps off.
        Assert.False(SupplyPlan.Refills(SupplyPlan.RefillReach + 0.1f, 0f, 0f, held: false));
        Assert.False(SupplyPlan.Refills(1.5f, 0f, 1.5f, held: false));
        // Up on a platform or a cab floor well above it.
        Assert.False(SupplyPlan.Refills(0f, 2.5f, 0f, held: false));
    }

    [Fact] public void APlayersCrateLeftLyingLooseIsClearedOnceThePlayerIsFarOff()
    {
        // Set down at a supply place or dropped on open ground alike.
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: 20f));
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: SupplyPlan.ClearReach));
        Assert.True(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: SupplyPlan.ClearReach + 1f));
        Assert.True(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: 5000f));
    }

    [Fact] public void ACrateIsClearedBeforeTheGameWouldSweepItToLostAndFound() =>
        // RespawnOnDrop sends a player's item there 200 m off; unowned ones sleep at 192 m.
        Assert.True(SupplyPlan.ClearReach < 192f && SupplyPlan.ClearReach >= 150f);

    [Fact] public void ACrateStashedHeldOrCarriedIsKeptHoweverFarThePlayerIs()
    {
        // Aboard an engine or tender (or on a home's shelf), in a hand, or in the inventory.
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: true, playerDistance: 5000f));
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: true, carried: false, aboard: false, playerDistance: 5000f));
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: true, aboard: false, playerDistance: 5000f));
    }

    [Fact] public void ACrateInTheLostAndFoundIsAlwaysCleared()
    {
        Assert.True(SupplyPlan.Clears(claimed: true, inLostAndFound: true, held: false, carried: false, aboard: false, playerDistance: float.NaN));
        Assert.True(SupplyPlan.Clears(claimed: true, inLostAndFound: true, held: false, carried: false, aboard: false, playerDistance: 1f));
    }

    [Fact] public void ASupplyPlacesOwnStockIsNeverCleared()
    {
        Assert.False(SupplyPlan.Clears(claimed: false, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: 5000f));
        Assert.False(SupplyPlan.Clears(claimed: false, inLostAndFound: true, held: false, carried: false, aboard: false, playerDistance: 5000f));
    }

    [Fact] public void ALooseCrateIsNotClearedWhileThePlayersDistanceIsUnknown()
    {
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: float.NaN));
        Assert.False(SupplyPlan.Clears(claimed: true, inLostAndFound: false, held: false, carried: false, aboard: false, playerDistance: float.PositiveInfinity));
    }

    [Fact] public void ACrateWhoseDistanceIsNoNumberIsNotRefilled()
    {
        Assert.False(SupplyPlan.Refills(float.NaN, 0f, 0f, held: false));
        Assert.False(SupplyPlan.Refills(0f, float.PositiveInfinity, 0f, held: false));
    }
    [Theory]
    [InlineData(0f, 10f, "ahead")]
    [InlineData(10f, 10f, "ahead to the right")]
    [InlineData(-10f, 10f, "ahead to the left")]
    [InlineData(10f, 0f, "to the right")]
    [InlineData(-10f, -0.5f, "to the left")]
    [InlineData(10f, -10f, "behind to the right")]
    [InlineData(0f, -10f, "behind you")]
    [InlineData(-0.5f, -10f, "behind you")]
    public void TheHintSaysWhichWayFromTheView(float dx, float dz, string said) =>
        Assert.Equal(said, SupplyPlan.Bearing(dx, dz, 0f, 1f));

    [Fact]
    public void TheHintTurnsWithTheView()
    {
        // Facing east, a place to the north is on the left.
        Assert.Equal("to the left", SupplyPlan.Bearing(0f, 50f, 1f, 0f));
        Assert.Equal("nearby", SupplyPlan.Bearing(1f, 1f, 0f, 0f));
        Assert.Equal("nearby", SupplyPlan.Bearing(float.NaN, 1f, 0f, 1f));
    }

    [Theory]
    [InlineData(3f, "10 m")]
    [InlineData(124f, "120 m")]
    [InlineData(994f, "990 m")]
    [InlineData(1440f, "1.4 km")]
    [InlineData(-1f, "a way")]
    public void TheHintSaysHowFar(float metres, string said) => Assert.Equal(said, SupplyPlan.Distance(metres));

    [Fact]
    public void TheColdFiresAdviceNamesTheNearestSuppliesWhenNoneAreAtHand()
    {
        var fire = new FireModel(StarterTimingReport.S282);
        var hint = new SupplyHint("wood and rags", "the Steel Mill engine shed, 120 m behind you");
        var cold = FiringAdvice.ForCoal(fire, 1f, 1f, new InjectorReading[0], supplies: hint).Text;
        Assert.Equal("The fire's out: the nearest wood and rags are by the Steel Mill engine shed, 120 m behind you. Lay four or more pieces together through the open door, then a burning oiled rag.", cold);
        fire.AddWood(4 * StarterFuel.PieceMass, GrateZone.UnderDoor);
        var laid = FiringAdvice.ForCoal(fire, 1f, 1f, new InjectorReading[0], supplies: new SupplyHint("rags", "the CS engine shed, 40 m ahead")).Text;
        Assert.StartsWith("Wood is laid: the nearest rags are by the CS engine shed, 40 m ahead.", laid);
        // With the lighter lighting coal, the supplies aren't needed.
        Assert.DoesNotContain("nearest", FiringAdvice.ForCoal(new FireModel(StarterTimingReport.S282), 1f, 1f, new InjectorReading[0], lighterLightsCoal: true, supplies: hint).Text);
        Assert.Contains("take wood and a rag", FiringAdvice.ForCoal(new FireModel(StarterTimingReport.S282), 1f, 1f, new InjectorReading[0]).Text);
    }
}
