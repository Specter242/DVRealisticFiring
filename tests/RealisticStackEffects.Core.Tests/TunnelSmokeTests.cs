using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

/// <summary>
/// Smoke under a tunnel's roof: held under it and between the walls, and
/// spread along it by a ceiling jet that slows.
/// </summary>
public class TunnelSmokeTests
{
    [Fact]
    public void A_particle_sits_under_the_roof_by_a_share_of_its_size_up_to_a_metre()
    {
        Assert.Equal(6.4f, TunnelSmoke.Cap(7f, 2f, 0f), 3);
        Assert.Equal(6f, TunnelSmoke.Cap(7f, 5f, 0f), 3);
    }

    [Fact]
    public void A_low_roof_still_lets_the_smoke_leave_the_stack()
    {
        Assert.Equal(5f, TunnelSmoke.Cap(5.2f, 4f, 5f), 3);
    }

    [Fact]
    public void A_particle_cannot_rise_through_the_cap_between_turns()
    {
        Assert.Equal(1.25f, TunnelSmoke.RiseLimit(0.5f, 0.4f), 3);
        Assert.Equal(5f, TunnelSmoke.RiseLimit(0.5f, 0.1f), 3);
        Assert.Equal(0f, TunnelSmoke.RiseLimit(-0.1f, 0.4f));
    }

    [Fact]
    public void A_particle_keeps_off_the_walls_by_a_share_of_its_size()
    {
        Assert.Equal(TunnelSmoke.HalfWidth, TunnelSmoke.WallReach(0f), 3);
        Assert.True(TunnelSmoke.WallReach(4f) < TunnelSmoke.HalfWidth);
        Assert.Equal(0f, TunnelSmoke.WallReach(100f));
    }

    [Fact]
    public void No_weather_wind_blows_under_the_roof_and_all_of_it_in_the_open()
    {
        Assert.Equal(0f, TunnelSmoke.WindShare(1.6f, 1f));
        Assert.Equal(1.6f, TunnelSmoke.WindShare(1.6f, 0f));
    }

    [Fact]
    public void Smoke_changes_over_at_a_portal_without_a_snap()
    {
        var shelter = TunnelSmoke.Shelter(0f, true, 0.016f);
        Assert.InRange(shelter, 0.02f, 0.2f);
        for (var i = 0; i < 125; i++)
            shelter = TunnelSmoke.Shelter(shelter, true, 0.016f);
        Assert.Equal(1f, shelter);
        shelter = TunnelSmoke.Shelter(shelter, false, 0.016f);
        Assert.InRange(shelter, 0.8f, 0.98f);
        for (var i = 0; i < 125; i++)
            shelter = TunnelSmoke.Shelter(shelter, false, 0.016f);
        Assert.Equal(0f, shelter);
    }

    [Fact]
    public void The_change_at_a_portal_is_the_same_at_any_frame_rate()
    {
        var once = TunnelSmoke.Shelter(0f, true, 0.2f);
        var steps = 0f;
        for (var i = 0; i < 10; i++)
            steps = TunnelSmoke.Shelter(steps, true, 0.02f);
        Assert.Equal(once, steps, 3);
    }

    [Fact]
    public void The_ceiling_jet_slows_as_it_goes()
    {
        var first = TunnelSmoke.JetSpeed(3f, 0f);
        Assert.Equal(TunnelSmoke.JetShare * 3f, first, 3);
        Assert.True(TunnelSmoke.JetSpeed(3f, TunnelSmoke.JetSlowing) < 0.4f * first);
        Assert.Equal(0f, TunnelSmoke.JetSpeed(-1f, 0f));
    }
}
