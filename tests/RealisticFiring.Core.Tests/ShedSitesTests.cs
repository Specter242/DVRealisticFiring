using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// The shed stands look only for the sites a map has, and less often while
/// nothing new turns up (#239: on Murphy Branch, a scene-wide search every
/// 2 s for the stock map's roundhouses cost about 50 ms each time).
/// </summary>
public class ShedSitesTests
{
    private static readonly (string, string)[] Roundhouses = { ("T_HB_1", "HB-T1-"), ("T-CS-1", "CS-M-"), ("T_SW_1", "SW-T1-") };
    private static readonly (string, string)[] Shops = { ("shop SM-A-02-P", "SM-A-02-P"), ("shop CW-A-02-D", "CW-A-02-D") };

    [Fact]
    public void StockTracksExpectEverySiteWhoseTracksAreThere()
    {
        var ids = new[] { "HB-T1-01-P", "HB-T1-03-P", "CS-M-24-P", "SW-T1-01-P", "SM-A-02-P", "CW-A-02-D", "#Y-#S-129-#T" };
        Assert.Equal(new[] { "T_HB_1", "T-CS-1", "T_SW_1", "shop SM-A-02-P", "shop CW-A-02-D" },
            ShedSites.Expected(ids, Roundhouses, Shops));
    }

    [Fact]
    public void AnotherMapExpectsNone()
    {
        var murphy = new[] { "AN-A-01-P", "AL-Y-02-S", "#Y-#S-12-#T", "MB-T1-01-P" };
        Assert.Empty(ShedSites.Expected(murphy, Roundhouses, Shops));
    }

    [Fact]
    public void APartMapExpectsOnlyItsOwn()
    {
        var ids = new[] { "HB-T1-02-P", "CW-A-02-D", "", null! };
        Assert.Equal(new[] { "T_HB_1", "shop CW-A-02-D" }, ShedSites.Expected(ids, Roundhouses, Shops));
    }

    [Fact]
    public void AShopIsItsTrackExactlyNotAPrefix()
    {
        Assert.Empty(ShedSites.Expected(new[] { "SM-A-02-P2" }, Roundhouses, Shops));
    }

    [Fact]
    public void LooksLessOftenWhileNothingTurnsUpAndSoonOnceSomethingDoes()
    {
        var looking = new ScanBackoff(2f, 30f);
        Assert.Equal(new[] { 2f, 4f, 8f, 16f, 30f, 30f },
            Enumerable.Range(0, 6).Select(_ => looking.After(false)).ToArray());
        Assert.Equal(2f, looking.After(true));
        Assert.Equal(2f, looking.After(false));
        looking.After(false);
        looking.Reset();
        Assert.Equal(2f, looking.Interval);
    }

    [Fact]
    public void RejectsABackwardRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScanBackoff(0f, 30f));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScanBackoff(5f, 2f));
    }
}
