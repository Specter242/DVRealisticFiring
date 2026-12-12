using Xunit;

namespace RealisticFiring.Core.Tests;

public class CustomMapShedManifestTests
{
    private const string SampleManifest = """
    {
      "format": 1,
      "map": "MurphyBranchPoCRailroader",
      "roundhouses": [
        {
          "id": "bryson-roundhouse",
          "area": "BC",
          "turntableId": "bryson",
          "pivot": [38818.82, 129.08, 44750.85],
          "stallTracks": ["rh-bryson-1", "rh-bryson-2"],
          "repairStall": "rh-bryson-1",
          "stalls": [
            {
              "track": "rh-bryson-1",
              "trackStart": [38807.06, 129.08, 44754.55],
              "logicTrackId": "BC-T-01-P",
              "steam": { "along": 22, "aside": -2.7, "turn": 0, "worldPos": [38785.27, 128.91, 44758.59] },
              "water": { "along": -4.8, "aside": 0, "turn": 0, "worldPos": [38780.69, 128.91, 44760.03] },
              "deckEnd": "start"
            },
            {
              "track": "rh-bryson-2",
              "trackStart": [38806.56, 129.08, 44752.19],
              "trackObject": "[#] rh-bryson-2",
              "steam": { "along": 22, "aside": -2.7, "turn": 0 },
              "water": { "along": -4.8, "aside": 0, "turn": 0 },
              "deckEnd": "start"
            }
          ]
        }
      ],
      "shops": [
        {
          "id": "ew-repair-west",
          "shed": "repair-west",
          "area": "WH",
          "track": "ind-wh-e-engine-1",
          "trackStart": [47427.5, 163.98, 44156.73],
          "trackObject": "[#] ind-wh-e-engine-1",
          "repair": true,
          "steam": { "along": 48.89, "aside": -3.1, "turn": 0, "worldPos": [47468.48, 163.29, 44129.83] },
          "water": { "along": 3.2, "aside": 0, "turn": 0, "worldPos": [47465.98, 163.29, 44131.83] }
        }
      ],
      "startingSupplies": [
        {
          "id": "ew-repair-west",
          "area": "WH",
          "track": "ind-wh-e-engine-1",
          "trackStart": [47427.5, 163.98, 44156.73],
          "trackObject": "[#] ind-wh-e-engine-1",
          "along": 52.89,
          "side": -1,
          "aside": 4.5,
          "worldPos": [47472.47, 162.93, 44128.41],
          "yaw": -51.16,
          "firewood": [47472.78, 162.94, 44128.16],
          "rags": [47472.16, 162.93, 44128.66]
        }
      ]
    }
    """;

    [Fact]
    public void ALocomotivesFitOfTheSameFileNameIsNoMaps()
    {
        Assert.True(CustomMapShedManifest.IsMaps(SampleManifest));
        Assert.False(CustomMapShedManifest.IsMaps("""{ "schemaVersion": 1, "livery": "X" }"""));
        Assert.False(CustomMapShedManifest.IsMaps("{bad json"));
    }

    [Fact]
    public void ParsesRoundhousesShopsAndStartingSupplies()
    {
        Assert.True(CustomMapShedManifest.TryParse(SampleManifest, out var manifest, out var error), error);
        Assert.NotNull(manifest);
        Assert.Equal(1, manifest.Format);
        Assert.Equal("MurphyBranchPoCRailroader", manifest.Map);
        Assert.True(manifest.MatchesMap("MurphyBranchPoCRailroader"));
        Assert.True(manifest.MatchesMap("  murphybranchpocrailroader  "));
        Assert.False(manifest.MatchesMap("OtherMap"));

        var rh = Assert.Single(manifest.Roundhouses);
        Assert.Equal("bryson-roundhouse", rh.Id);
        Assert.Equal("bryson", rh.TurntableId);
        Assert.Equal("rh-bryson-1", rh.RepairStall);
        Assert.True(rh.Pivot.HasValue);
        Assert.Equal(2, rh.Stalls.Count);
        Assert.Equal("BC-T-01-P", rh.Stalls[0].LogicTrackId);
        Assert.Equal(-2.7f, rh.Stalls[0].Steam.Aside, 3);
        Assert.Equal(-4.8f, rh.Stalls[0].Water.Along, 3);

        var shop = Assert.Single(manifest.Shops);
        Assert.Equal("ew-repair-west", shop.Id);
        Assert.Equal("WH", shop.Area);
        Assert.Equal("[#] ind-wh-e-engine-1", shop.TrackObject);
        Assert.True(shop.Repair);
        Assert.Equal(48.89f, shop.Steam.Along, 2);

        var supply = Assert.Single(manifest.StartingSupplies);
        Assert.Equal("ew-repair-west", supply.Id);
        Assert.Equal(-1, supply.Side);
        Assert.True(supply.WorldPos.HasValue);
        Assert.True(supply.Firewood.HasValue);
        Assert.True(supply.Rags.HasValue);
        Assert.NotNull(supply.Yaw);
        Assert.Equal(-51.16f, supply.Yaw!.Value, 2);
    }

    [Fact]
    public void MatchesShedTracksWithAndWithoutMapifyPrefix()
    {
        Assert.True(CustomMapShedManifest.TryParse(SampleManifest, out var manifest, out _));

        Assert.True(manifest.IsShedTrackId("BC-T-01-P"));
        Assert.True(manifest.IsShedTrackId("rh-bryson-1"));
        Assert.True(manifest.IsShedTrackId("[#] rh-bryson-2"));
        Assert.True(manifest.IsShedTrackId("rh-bryson-2"));
        Assert.True(manifest.IsShedTrackId("ind-wh-e-engine-1"));
        Assert.True(manifest.IsShedTrackId("[#] ind-wh-e-engine-1"));
        Assert.False(manifest.IsShedTrackId("main-23"));
        Assert.False(manifest.IsShedTrackId(""));

        Assert.True(manifest.HasRoundhouseInArea("BC"));
        Assert.False(manifest.HasRoundhouseInArea("WH"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{bad json")]
    [InlineData("{\"format\": 2, \"map\": \"MurphyBranchPoCRailroader\"}")]
    [InlineData("{\"format\": 1, \"map\": \"\"}")]
    public void RejectsMalformedOrUnsupportedManifests(string json)
    {
        Assert.False(CustomMapShedManifest.TryParse(json, out var manifest, out var error));
        Assert.Null(manifest);
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void SkipsIncompleteEntriesWithoutFailingWholeManifest()
    {
        const string json = """
        {
          "format": 1,
          "map": "TestMap",
          "roundhouses": [
            { "id": "empty-rh", "stalls": [] }
          ],
          "shops": [
            { "id": "broken-shop", "track": "t1" },
            { "id": "good-shop", "area": "A", "track": "t2", "steam": { "along": 10, "aside": 3 } }
          ],
          "startingSupplies": [
            { "id": "no-pos-or-track" },
            { "id": "world-only", "area": "A", "worldPos": [1, 2, 3], "yaw": 90 }
          ]
        }
        """;
        Assert.True(CustomMapShedManifest.TryParse(json, out var manifest, out var error), error);
        Assert.Empty(manifest.Roundhouses);
        Assert.Single(manifest.Shops);
        Assert.Equal("good-shop", manifest.Shops[0].Id);
        Assert.Single(manifest.StartingSupplies);
        Assert.Equal("world-only", manifest.StartingSupplies[0].Id);
    }
}
