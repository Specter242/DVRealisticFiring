using RealisticFiring.Core;
using RealisticStackEffects;

namespace RealisticFiring.Core.Tests;

/// <summary>Shared helpers: a stock-formula reference and a scripted fireman.</summary>
internal static class FireTestKit
{
    public const float Dt = 0.05f;

    /// <summary>Air mass per kg of coal in the stock model (stoichiometric × 1.2).</summary>
    public const float StockAirPerCoal = 13.899433f;

    /// <summary>
    /// The heat a fire should give at a steady combustion rate with full
    /// oxygen availability: rate × 32 MJ/kg × the boiler's efficiency there,
    /// lerp(0.8, efficiencyAtMax, rate / maxRate).
    /// </summary>
    public static double CurveHeat(FireboxParameters p, double rate)
    {
        var t = Math.Clamp(rate / p.MaxCombustionRate, 0, 1);
        var light = Math.Max(0.8, p.EfficiencyAtMaxCombustion);
        var efficiency = light + (p.EfficiencyAtMaxCombustion - light) * t;
        return rate * FireboxParameters.CoalHeatContent * efficiency;
    }

    public static FireInputs Inputs(float airFlow, float door = 0f) => new FireInputs
    {
        AirFlow = airFlow,
        DoorOpening = door,
        StartupMultiplier = 1f,
        BoilerTemperature = 100f,
    };

    /// <summary>Coal that never clinkers, for tests about something else.</summary>
    public static readonly FireTuning CleanCoal = new FireTuning { ClinkerTendency = 0f };

    /// <summary>A lit fire with the given coal spread evenly and already burning.</summary>
    public static FireModel BurningFire(FireboxParameters p, float coal, FireTuning? tuning = null)
    {
        var fire = new FireModel(p, tuning);
        fire.Restore(fireOn: true, coalMass: coal);
        return fire;
    }

    public static void Run(FireModel fire, FireInputs inputs, float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt)
            fire.Step(Dt, inputs);
    }

    /// <summary>
    /// The bytes <paramref name="pass"/> allocates every time it runs: the
    /// least of a few passes. A pass can now and then allocate once for reasons
    /// that are not its own (on a busy machine these tests failed so, one at a
    /// time); code that makes garbage makes it on every pass.
    /// </summary>
    public static long Allocated(Action pass)
    {
        var least = long.MaxValue;
        for (var i = 0; i < 4; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            pass();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        return least;
    }
}

/// <summary>A fire tended by a <see cref="Fireman"/> at a share of the stock maximum rate.</summary>
internal sealed class TendedFire
{
    public TendedFire(FireboxParameters p, float load, float coalFactor = 1f, float settleSeconds = 600f, FireTuning? tuning = null)
    {
        var rate = load * p.MaxCombustionRate;
        Inputs = FireTestKit.Inputs(rate * FireTestKit.StockAirPerCoal);
        TargetCoal = Math.Min(p.MaxCoalCapacity, coalFactor * rate * p.BurnTime);
        Fire = FireTestKit.BurningFire(p, TargetCoal, tuning);
        Run(settleSeconds);
    }

    public FireModel Fire { get; }

    public Fireman Fireman { get; } = new Fireman();

    public FireInputs Inputs;

    public float TargetCoal { get; }

    /// <summary>Runs with tending; returns the coal burned.</summary>
    public double Run(float seconds)
    {
        double burned = 0;
        for (var t = 0f; t < seconds; t += FireTestKit.Dt)
        {
            Fireman.Tend(Fire, TargetCoal, FireTestKit.Dt);
            burned += Fire.Step(FireTestKit.Dt, Inputs);
        }
        return burned;
    }
}

/// <summary>
/// A competent fireman: follows the fire, shoveling where it needs coal most
/// to hold the coal on the grate around a target, keeps the door closed, and
/// shakes the grate on a fixed interval.
/// </summary>
internal sealed class Fireman
{
    private readonly float shovelMass;
    private readonly float shakeInterval;
    private float sinceShake;

    public Fireman(float shovelMass = 2.5f, float shakeInterval = 300f)
    {
        this.shovelMass = shovelMass;
        this.shakeInterval = shakeInterval;
    }

    public float CoalFed { get; private set; }

    public void Tend(FireModel fire, float targetCoal, float dt)
    {
        while (fire.CoalMass + shovelMass / 2f <= targetCoal)
            CoalFed += fire.AddCoal(shovelMass, fire.NeediestZone());

        sinceShake += dt;
        if (sinceShake >= shakeInterval)
        {
            fire.ShakeGrate();
            sinceShake = 0f;
        }
    }
}
