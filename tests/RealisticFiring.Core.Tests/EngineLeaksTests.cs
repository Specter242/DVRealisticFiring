using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>
/// The air pump's packing and drain and the turret's valve stems (#190):
/// modest weeps and puffs that follow the pump, and a cold start's blow
/// that fades as the pump warms.
/// </summary>
public class EngineLeaksTests
{
    private const float Dt = 0.02f;

    private static AirPumpLeaks Run(AirPumpLeaks pump, float seconds, float gauge, bool open, float rate, Action<AirPumpLeaks>? each = null)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            pump.Update(Dt, gauge, open, rate);
            each?.Invoke(pump);
        }
        return pump;
    }

    [Fact]
    public void NoSteamNoLeaks()
    {
        var pump = Run(new AirPumpLeaks(), 5f, 0f, true, 1f);
        Assert.Equal(0f, pump.Weep);
        Assert.Equal(0f, pump.Puff);
        Assert.Equal(0f, pump.ColdBlow);
        pump = Run(new AirPumpLeaks(), 5f, 12f, false, 1f);
        Assert.Equal(0f, pump.Weep);
        Assert.Equal(0f, pump.Puff);
    }

    [Fact]
    public void StandingPumpWeepsButDoesNotPuff()
    {
        var pump = Run(new AirPumpLeaks(), 5f, 12f, true, 0f);
        Assert.Equal(AirPumpLeaks.WeepShare, pump.Weep, 3);
        Assert.Equal(0f, pump.Puff);
        Assert.Equal(0f, pump.Strokes);
    }

    [Fact]
    public void PuffsComeOnceAStrokeAndFasterWhenPumpingHard()
    {
        int Puffs(float rate)
        {
            var count = 0;
            var was = false;
            Run(new AirPumpLeaks(), 20f, 12f, true, rate, p =>
            {
                var on = p.Puff > 0.01f;
                if (on && !was)
                    count++;
                was = on;
            });
            return count;
        }
        var idle = Puffs(0.05f);
        var full = Puffs(1f);
        Assert.InRange(idle, 6, 12);
        Assert.InRange(full, 36, 42);
    }

    [Fact]
    public void PuffsAreSmallerThanAGland()
    {
        var most = 0f;
        Run(new AirPumpLeaks(), 10f, 12f, true, 1f, p => most = Math.Max(most, p.Puff));
        Assert.InRange(most, 0.5f, AirPumpLeaks.FullPuff + 1e-4f);
        var idle = 0f;
        Run(new AirPumpLeaks(), 10f, 12f, true, 0.05f, p => idle = Math.Max(idle, p.Puff));
        Assert.True(idle < 0.4f && idle < most);
    }

    [Fact]
    public void ACarFoundInSteamStartsWarmAndDoesNotBlow()
    {
        var pump = Run(new AirPumpLeaks(), 1f, 12f, true, 1f);
        Assert.Equal(0f, pump.ColdBlow);
    }

    [Fact]
    public void ColdStartBlowsAndFadesAsItWarms()
    {
        var pump = new AirPumpLeaks();
        Run(pump, 1f, 0f, false, 0f);
        Assert.Equal(0f, pump.Warmth);
        Run(pump, 1f, 8f, true, 0.6f);
        Assert.InRange(pump.ColdBlow, 0.8f * AirPumpLeaks.ColdBlowShare, AirPumpLeaks.ColdBlowShare);
        var early = pump.ColdBlow;
        Run(pump, 60f, 8f, true, 0.6f);
        Assert.True(pump.ColdBlow < early * 0.4f);
        Run(pump, 120f, 8f, true, 0.6f);
        Assert.Equal(0f, pump.ColdBlow);
    }

    [Fact]
    public void ShutOffLongEnoughItStartsColdAgain()
    {
        var pump = Run(new AirPumpLeaks(), 1f, 12f, true, 1f);
        Run(pump, 3600f, 12f, false, 0f);
        Assert.True(pump.Warmth < 0.05f);
        Run(pump, 0.5f, 12f, true, 1f);
        Assert.True(pump.ColdBlow > 0.05f);
    }

    [Fact]
    public void BadInputIsQuiet()
    {
        var pump = new AirPumpLeaks();
        pump.Update(float.NaN, float.NaN, true, float.NaN);
        Assert.Equal(0f, pump.Weep);
        Assert.Equal(0f, pump.Puff);
        Assert.Equal(0f, AirPumpLeaks.Pulse(float.NaN));
    }

    [Fact]
    public void TurretWeepsMoreWithAValveOpen()
    {
        Assert.Equal(0f, TurretLeaks.Weep(0f, true));
        Assert.Equal(0f, TurretLeaks.Weep(float.NaN, true));
        var shut = TurretLeaks.Weep(12f, false);
        var open = TurretLeaks.Weep(12f, true);
        Assert.True(open > shut && shut > 0f);
        Assert.True(open <= 1f);
        Assert.True(TurretLeaks.Weep(3f, true) < open);
    }
}
