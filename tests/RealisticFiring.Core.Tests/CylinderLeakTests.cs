using System;
using RealisticChuffs.Core;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests;

/// <summary>Open cylinder cocks and worn rings and valves: steam leaking while each end is under steam (#163).</summary>
public class CylinderLeakTests
{
    private static readonly ValveGear Gear = new ValveGear();

    // The S282: 26 by 30 in. on 63-in. drivers.
    private static LeakInputs S282(float kmh, float cutoff, float cocks = 1f, float blow = 0f) => new LeakInputs
    {
        Cylinders = 2,
        Bore = 0.66f,
        Stroke = 0.762f,
        Events = Gear.Events(cutoff),
        Clearance = 0.1f,
        TurnsPerSecond = (float)(kmh / 3.6 / (Math.PI * 1.6)),
        Pressure = 13f,
        SteamTemperature = 300f,
        Cocks = cocks,
        Blow = blow,
    };

    [Fact]
    public void Shut_cocks_and_tight_rings_leak_nothing()
    {
        var leaks = CylinderLeaks.Of(S282(30f, 0.4f, cocks: 0f, blow: 0f));
        Assert.Equal(0f, leaks.Leak);
        Assert.Equal(0f, leaks.CockRate);
        Assert.Equal(0f, leaks.BlowRate);
        Assert.Equal(0f, leaks.Exhaust(0f, 0f, 1f));
    }

    [Fact]
    public void Open_cocks_lose_most_at_a_slow_start_and_little_at_speed()
    {
        var crawl = Retained(S282(5f, 0.75f));
        var running = Retained(S282(60f, 0.25f));
        Assert.True(crawl < running, $"{crawl} {running}");
        Assert.True(running > 0.9f, $"at speed {running}");
        Assert.True(crawl < 0.95f, $"at a crawl {crawl}");
        // The cocks pass the same steam a second at any speed: the stroke's share shrinks as it shortens.
        Assert.Equal(CylinderLeaks.Of(S282(5f, 0.5f)).CockRate, CylinderLeaks.Of(S282(60f, 0.5f)).CockRate, 4);
    }

    [Fact]
    public void A_cock_passes_a_choked_orifices_flow()
    {
        // A ¾-in. cock at 13 bar, 300 °C: Cd·A·p·√γ(2/(γ+1))^((γ+1)/(2(γ−1)))/√(RT), about 0.38 kg/s; two
        // cylinders, each with an end under admission for its share of a half turn.
        var at = S282(30f, 0.5f);
        var leaks = CylinderLeaks.Of(at);
        var area = Math.PI / 4 * 0.01905 * 0.01905;
        var oneCock = 0.8 * area * 13e5 * 0.6673 / Math.Sqrt(461.5 * 573.15);
        var admitting = (at.Events.CutoffAngle - Math.Max(0f, at.Events.AdmissionAngle)) / Math.PI;
        Assert.Equal(2 * admitting * oneCock, leaks.CockRate, 2);
    }

    [Fact]
    public void Half_open_cocks_leak_half()
    {
        var open = CylinderLeaks.Of(S282(10f, 0.6f));
        var half = CylinderLeaks.Of(S282(10f, 0.6f, cocks: 0.5f));
        Assert.Equal(open.CockLeak / 2f, half.CockLeak, 5);
        Assert.Equal(open.CockRate / 2f, half.CockRate, 5);
    }

    [Fact]
    public void The_leak_lowers_the_release_and_the_work()
    {
        var events = Gear.Events(0.4f);
        var tight = new CylinderCycle(events, 0.1f, 1.3f, 13f, 1.1f);
        var leaky = new CylinderCycle(events, 0.1f, 1.3f, 13f, 1.1f, leak: 0.5f);
        Assert.Equal(1f, tight.Retained);
        Assert.True(leaky.Retained < 1f && leaky.Retained > 0.5f, $"{leaky.Retained}");
        // The steam left expands as p·ρⁿ.
        Assert.Equal(tight.ReleasePressure * Math.Pow(leaky.Retained, 1.3), leaky.ReleasePressure, 3);
        Assert.True(leaky.MeanEffectivePressure < tight.MeanEffectivePressure);
        // To cut-off the port keeps the cylinder at the chest's pressure.
        Assert.Equal(tight.Working(0.2f), leaky.Working(0.2f));
        // The leak's own expansion, integrated, agrees with the closed form with none.
        var none = new CylinderCycle(events, 0.1f, 1.3f, 13f, 1.1f, leak: 1e-7f);
        Assert.Equal(tight.MeanEffectivePressure, none.MeanEffectivePressure, 2);
    }

    [Fact]
    public void Blowing_steam_reaches_the_blast_pipe_and_the_cocks_steam_does_not()
    {
        var cocks = CylinderLeaks.Of(S282(20f, 0.5f, cocks: 1f, blow: 0f));
        var blow = CylinderLeaks.Of(S282(20f, 0.5f, cocks: 0f, blow: 1f));
        const float stroke = 1.0f, strokes = 4f;
        var cockRetained = new CylinderCycle(Gear.Events(0.5f), 0.1f, 1.3f, 13f, 1f, cocks.Leak).Retained;
        var blowRetained = new CylinderCycle(Gear.Events(0.5f), 0.1f, 1.3f, 13f, 1f, blow.Leak).Retained;
        // Out the cocks: less reaches the stack than was admitted.
        Assert.True(cocks.Exhaust(stroke, strokes, cockRetained) < stroke * strokes);
        Assert.Equal(0f, cocks.SteadyBlow(stroke, strokes, cockRetained));
        // Past the rings: all of it does, and more, part of it steadily between the beats.
        Assert.Equal(stroke * strokes + blow.BlowRate, blow.Exhaust(stroke, strokes, blowRetained), 4);
        Assert.True(blow.SteadyBlow(stroke, strokes, blowRetained) > blow.BlowRate);
    }

    [Fact]
    public void Leaks_are_bounded_when_the_crank_stands()
    {
        var standing = CylinderLeaks.Of(S282(0f, 0.75f, cocks: 1f, blow: 1f));
        Assert.True(standing.Leak <= 8f && standing.Leak > 0f);
        Assert.True(standing.CockRate > 0f && !float.IsInfinity(standing.CockRate));
        var nan = CylinderLeaks.Of(new LeakInputs { Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Events = Gear.Events(0.5f), Clearance = 0.1f,
            TurnsPerSecond = float.NaN, Pressure = float.NaN, SteamTemperature = float.NaN, Cocks = float.NaN, Blow = 1f });
        Assert.False(float.IsNaN(nan.Leak) || float.IsNaN(nan.BlowRate));
    }

    [Fact]
    public void The_synthesizer_beats_softer_with_a_leak_and_blows_between_them()
    {
        static (double Rms, double Gap) Play(float leak, float blow)
        {
            const int rate = 48000;
            var synth = new ExhaustSynth(new ExhaustSpec(), new ExhaustTuning(), rate, 7);
            var state = new ExhaustState { TurnsPerSecond = 0.6f, Cutoff = 0.75f, Chest = 13f, Leak = leak, Blow = blow };
            var buffer = new float[rate * 4];
            synth.Render(buffer, 0, buffer.Length, state, state);
            double squares = 0, quietest = double.MaxValue, loudest = 0;
            const int window = rate / 100;
            for (var i = rate; i < buffer.Length; i++) squares += buffer[i] * buffer[i];
            for (var i = rate; i + window <= buffer.Length; i += window)
            {
                double sum = 0;
                for (var j = 0; j < window; j++) sum += buffer[i + j] * buffer[i + j];
                quietest = Math.Min(quietest, Math.Sqrt(sum / window));
                loudest = Math.Max(loudest, Math.Sqrt(sum / window));
            }
            return (Math.Sqrt(squares / (buffer.Length - rate)), 20 * Math.Log10(loudest / Math.Max(1e-9, quietest)));
        }
        var tight = Play(0f, 0f);
        var leaky = Play(1f, 0f);
        var blowing = Play(0f, 1f);
        Assert.True(leaky.Rms < tight.Rms, $"{leaky.Rms} {tight.Rms}");
        Assert.True(blowing.Gap < tight.Gap - 6, $"beat over gap {blowing.Gap:F1} against {tight.Gap:F1} dB");
    }

    private static float Retained(LeakInputs at) =>
        new CylinderCycle(at.Events, at.Clearance, 1.3f, at.Pressure, 1f, CylinderLeaks.Of(at).Leak).Retained;
}

/// <summary>The rings' and valves' wear: of how the engine is worked, renewed at the shed.</summary>
public class CylinderBlowTests
{
    [Fact]
    public void Ordinary_running_wears_one_percent_a_hundred_kilometres()
    {
        var blow = new CylinderBlow();
        for (var i = 0; i < 1000; i++)
            blow.Step(new BlowInputs { Distance = 100f, Lubrication = 1f });
        Assert.Equal(0.01f, blow.Wear, 4);
    }

    [Fact]
    public void Running_dry_wears_two_percent_a_kilometre()
    {
        var dry = CylinderBlow.Added(new BlowInputs { Distance = 1000f, Lubrication = 0f });
        var half = CylinderBlow.Added(new BlowInputs { Distance = 1000f, Lubrication = 0.25f });
        var oiled = CylinderBlow.Added(new BlowInputs { Distance = 1000f, Lubrication = 0.6f });
        Assert.Equal(0.02f + 1e-4f, dry, 5);
        Assert.Equal(0.01f + 1e-4f, half, 5);
        Assert.Equal(1e-4f, oiled, 6);
    }

    [Fact]
    public void Drifting_and_priming_add_their_shares()
    {
        Assert.Equal(2f * 0.003f, CylinderBlow.Added(new BlowInputs { Lubrication = 1f, DriftHarm = 0.003f }), 6);
        Assert.Equal(0.05f * 0.2f, CylinderBlow.Added(new BlowInputs { Lubrication = 1f, PrimingHarm = 0.2f }), 6);
        Assert.Equal(0f, CylinderBlow.Added(new BlowInputs { Lubrication = float.NaN, Distance = float.NaN, DriftHarm = -1f }));
    }

    [Fact]
    public void Wear_tops_out_and_the_shed_repairs_its_share()
    {
        var blow = new CylinderBlow();
        blow.Step(new BlowInputs { PrimingHarm = 100f, Lubrication = 1f });
        Assert.Equal(1f, blow.Wear);
        blow.Repair(0.75f);
        Assert.Equal(0.25f, blow.Wear, 5);
        blow.Restore(2f);
        Assert.Equal(1f, blow.Wear);
    }
}
