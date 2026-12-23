using System;
using System.Linq;
using RealisticChuffs.Core;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>The synthesizer played live: on the game's beat, in the source's level and panning, shadowed in the cab, free when closed.</summary>
public class ExhaustVoiceTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;
    public ExhaustVoiceTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;
    private const int Rate = 48000;
    private const int Block = 1024;

    private static ExhaustVoice Voice(float open = 1f) => new ExhaustVoice(new ExhaustSpec(), new ExhaustTuning(), Rate, 7) { Open = open };

    // Runs the voice against a game crank turning steadily; the two-channel sound, each input sample as given.
    private static float[] Run(ExhaustVoice voice, float turns, double seconds, ref double time, double startCrank = 0.1, float left = 1f, float right = 1f)
    {
        var blocks = (int)(seconds * Rate / Block);
        var all = new float[blocks * Block * 2];
        var data = new float[Block * 2];
        for (var b = 0; b < blocks; b++)
        {
            voice.Post(new ExhaustDrive { Crank = Wrap(startCrank + turns * time), TurnsPerSecond = turns, Cutoff = 0.4f, Chest = 13f, Time = time });
            for (var i = 0; i < Block; i++)
            {
                data[2 * i] = left;
                data[2 * i + 1] = right;
            }
            voice.Fill(data, 2, time);
            Array.Copy(data, 0, all, b * Block * 2, data.Length);
            time += (double)Block / Rate;
        }
        return all;
    }

    private static double Wrap(double x) => x - Math.Floor(x);

    private static double Rms(float[] x, int from = 0) => Math.Sqrt(x.Skip(from).Average(v => (double)v * v));

    [Theory]
    [InlineData(1.5f)]
    [InlineData(-1.5f)]
    [InlineData(0.4f)]
    public void Its_beats_settle_on_the_games_going_either_way(float turns)
    {
        var voice = Voice();
        var time = 0.0;
        Run(voice, turns, 1.0, ref time);
        Assert.InRange(Math.Abs(voice.PhaseError), 0.0, 0.01);
    }

    [Fact]
    public void A_late_start_catches_up_by_trimming_the_speed()
    {
        var voice = Voice();
        var time = 0.0;
        Run(voice, 1.5f, 0.2, ref time);
        // The game's crank jumps a tenth of a turn, as after a stumble: the voice is still off just after, then back.
        Run(voice, 1.5f, 0.05, ref time, startCrank: 0.2);
        Assert.InRange(Math.Abs(voice.PhaseError), 0.05, 0.125);
        Run(voice, 1.5f, 6.0, ref time, startCrank: 0.2);
        Assert.InRange(Math.Abs(voice.PhaseError), 0.0, 0.01);
    }

    [Fact]
    public void It_keeps_the_sources_level_and_panning()
    {
        var voice = Voice();
        var time = 0.0;
        var sound = Run(voice, 1.5f, 1.0, ref time, left: 0.5f, right: 0.125f);
        Assert.True(Rms(sound) > 0.0);
        for (var i = 0; i < sound.Length; i += 2)
            Assert.Equal(sound[i] / 4f, sound[i + 1], 6);
    }

    [Fact]
    public void Closed_it_is_silent_and_costs_nothing()
    {
        var voice = Voice(0f);
        var time = 0.0;
        var sound = Run(voice, 1.5f, 1.0, ref time);
        Assert.All(sound, x => Assert.Equal(0f, x));
        Assert.Equal(0.0, voice.HeardSeconds);
    }

    [Fact]
    public void Opened_again_it_starts_on_the_beat()
    {
        var voice = Voice();
        var time = 0.0;
        Run(voice, 1.5f, 0.5, ref time);
        voice.Open = 0f;
        Run(voice, 1.5f, 1.0, ref time);
        voice.Open = 1f;
        Run(voice, 1.5f, 0.05, ref time);
        Assert.InRange(Math.Abs(voice.PhaseError), 0.0, 0.01);
    }

    [Fact]
    public void The_cab_takes_the_highs()
    {
        double Edge(float inCab)
        {
            var voice = Voice();
            voice.InCab = inCab;
            var time = 0.0;
            var sound = Run(voice, 1.5f, 4.0, ref time);
            var skip = Rate * 2 * 2;
            var change = 0.0;
            var level = 0.0;
            for (var i = skip + 2; i < sound.Length; i += 2)
            {
                change += Math.Pow(sound[i] - sound[i - 2], 2);
                level += sound[i] * sound[i];
            }
            return change / level;
        }

        Assert.True(Edge(1f) < Edge(0f) / 1.5, $"{Edge(1f):F3} against {Edge(0f):F3}");
        Assert.True(Edge(1f) > Edge(0f) / 6.0, $"{Edge(1f):F3} against {Edge(0f):F3}");
    }

    [Fact]
    public void Its_reflections_can_be_turned_down_and_at_full_change_nothing()
    {
        float[] Render(double? scale)
        {
            var synth = new ExhaustSynth(new ExhaustSpec(), new ExhaustTuning(), Rate, 7);
            if (scale.HasValue)
                synth.EchoScale = scale.Value;
            var state = new ExhaustState { TurnsPerSecond = 1.5f, Cutoff = 0.4f, Chest = 13f };
            var sound = new float[Rate];
            synth.Render(sound, 0, sound.Length, state, state);
            return sound;
        }

        Assert.Equal(Render(null), Render(1.0));
        Assert.NotEqual(Render(null), Render(0.4));
    }

    [Fact]
    public void A_crank_spinning_up_loses_its_lift_at_once()
    {
        // A slip: a crawl's lift, then the crank at 4 turns a second; within 0.2 s no lift is left (job 3080: eased
        // over 0.3 s, 0.6 s into a slip it was still 2.5).
        var voice = Voice();
        var time = 0.0;
        Run(voice, 0.4f, 2.0, ref time);
        Assert.True(voice.Lift > 5.0, $"lift at a crawl {voice.Lift:0.00}");
        Run(voice, 4f, 0.1, ref time);
        Assert.InRange(voice.Lift, 1.0, 1.15);
        Run(voice, 4f, 0.1, ref time);
        Assert.InRange(voice.Lift, 1.0, 1.01);
    }

    [Fact]
    public void The_merged_sound_at_speed_is_eased_down_and_slower_beats_are_left_alone()
    {
        Assert.Equal(1.0, ExhaustVoice.MergedGain(7.0, true));
        Assert.Equal(1.0, ExhaustVoice.MergedGain(ExhaustVoice.MergeFrom, false));
        Assert.Equal(1.0, ExhaustVoice.MergedGain(double.NaN, true));
        Assert.Equal(-3.0, 20.0 * Math.Log10(ExhaustVoice.MergedGain(19.0, true)), 6);
        Assert.Equal(-7.0, 20.0 * Math.Log10(ExhaustVoice.MergedGain(19.0, false)), 6);
        Assert.Equal(ExhaustVoice.MergedGain(-19.0, false), ExhaustVoice.MergedGain(19.0, false));
        var last = 1.0;
        for (var b = 12.0; b <= 30.0; b += 0.5)
        {
            var g = ExhaustVoice.MergedGain(b, false);
            Assert.True(g <= last + 1e-12, $"{b}: {g} over {last}");
            last = g;
        }
        // Outside more than in the cab, where the recordings' level was nearer.
        Assert.True(ExhaustVoice.MergedGain(16.0, false) < ExhaustVoice.MergedGain(16.0, true));
        Assert.Equal(-9.0, 20.0 * Math.Log10(ExhaustVoice.MergedGain(26.0, true)), 6);
        Assert.Equal(-13.0, 20.0 * Math.Log10(ExhaustVoice.MergedGain(26.0, false)), 6);
        Assert.Equal(ExhaustVoice.MergedGain(26.0, true), ExhaustVoice.MergedGain(40.0, true));
        var middle = 20.0 * Math.Log10(ExhaustVoice.MergedGain(22.5, true));
        Assert.True(middle < -3.0 && middle > -9.0, $"22.5 beats a second in the cab: {middle} dB");
    }

    [Fact]
    public void Slow_beats_are_lifted_and_brisk_ones_left_alone()
    {
        Assert.Equal(1.0, ExhaustVoice.LiftFor(1.7));
        Assert.Equal(1.0, ExhaustVoice.LiftFor(-2.0));
        Assert.Equal(Math.Pow(ExhaustVoice.LiftTurns / 0.5, 1.5), ExhaustVoice.LiftFor(0.5), 6);
        Assert.Equal(ExhaustVoice.MostLift, ExhaustVoice.LiftFor(0.0));
        double Level(float turns)
        {
            var spec = new ExhaustSpec { Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Clearance = 0.09f, NozzleDiameter = 0.15f, ChimneyLength = 1.6f,
                ChimneyDiameter = 0.48f, Superheated = true, SteamTemperature = 330f, Gear = new ValveGear { Lap = 1.5f, Lead = 0.25f, ExhaustLap = 0f, PortWidth = 2f } };
            var voice = new ExhaustVoice(spec, new ExhaustTuning(), Rate, 7) { Open = 1f };
            var buffer = new float[512];
            double squares = 0, t = 0, crank = 0;
            long n = 0;
            for (var b = 0; b < Rate * 5 / buffer.Length; b++)
            {
                voice.Post(new ExhaustDrive { Crank = crank, TurnsPerSecond = turns, Cutoff = 0.75f, Chest = 8f, Time = t });
                for (var i = 0; i < buffer.Length; i++) buffer[i] = 1f;
                voice.Fill(buffer, 1, t);
                if (b > Rate / buffer.Length)
                    foreach (var v in buffer) { squares += v * v; n++; }
                t += buffer.Length / (double)Rate;
                crank += turns * buffer.Length / (double)Rate;
            }
            return 10.0 * Math.Log10(squares / n);
        }
        var gap = Level(1.7f) - Level(0.4f);
        output.WriteLine($"1.7 against 0.4 turns a second: {gap:F1} dB");
        Assert.InRange(gap, 0.0, 8.0);
    }

    [Theory]
    [InlineData(12f, 0f, false, 12f)]
    [InlineData(12f, 1f, false, 10.9f)]
    [InlineData(12f, 0.5f, false, 11.45f)]
    [InlineData(12f, 0f, true, 6.5f)]
    [InlineData(12f, 1f, true, 5.4f)]
    [InlineData(1f, 1f, true, 1f)]
    [InlineData(0.2f, 0f, false, 1f)]
    [InlineData(float.NaN, 0f, false, 1f)]
    [InlineData(float.PositiveInfinity, 0f, false, 1f)]
    public void Effective_chest_applies_cock_and_crack_leaks_and_floors_at_one_bar(
        float pressure, float cocks, bool cracked, float expected)
    {
        Assert.Equal(expected, ExhaustVoice.EffectiveChest(pressure, cocks, cracked), 4);
    }

    [Fact]
    public void Crank_clock_holds_timestamp_between_network_ticks_and_resets_when_stopped_or_stale()
    {
        var clock = new CrankClock();
        // First sample anchors to now.
        Assert.Equal(10.0, clock.Stamp(0.25f, 2.0f, 10.0), 6);
        // Intermediate render frames with unchanged 24 Hz port hold the sample timestamp.
        Assert.Equal(10.0, clock.Stamp(0.25f, 2.0f, 10.011), 6);
        Assert.Equal(10.0, clock.Stamp(0.25f, 2.0f, 10.033), 6);
        // New network packet updates the timestamp.
        Assert.Equal(10.042, clock.Stamp(0.334f, 2.0f, 10.042), 6);
        // Stall past MaxHoldSeconds re-anchors to now.
        Assert.Equal(10.4, clock.Stamp(0.334f, 2.0f, 10.4), 6);
        // Standing still always stamps now.
        Assert.Equal(10.45, clock.Stamp(0.334f, 0.0f, 10.45), 6);
        Assert.Equal(10.50, clock.Stamp(0.334f, 0.01f, 10.50), 6);
        // Backward DSP clock jump re-anchors cleanly.
        Assert.Equal(2.0, clock.Stamp(0.334f, 2.0f, 2.0), 6);
        // NaN does not corrupt stored state.
        Assert.Equal(2.01, clock.Stamp(float.NaN, 2.0f, 2.01), 6);
        Assert.Equal(2.0, clock.Stamp(0.334f, 2.0f, 2.02), 6);
        // Reset clears previous sample.
        clock.Reset();
        Assert.Equal(2.05, clock.Stamp(0.334f, 2.0f, 2.05), 6);
    }

    [Fact]
    public void A_parked_or_distant_engine_holds_no_channel()
    {
        var gate = new VoiceGate();
        // Parked in reach from the start, and at work out of reach: never opened, never played.
        for (var t = 0f; t < 10f; t += 0.1f)
        {
            gate.Step(reached: true, sounds: VoiceGate.Sounds(0f, 0f), now: t);
            Assert.False(gate.Open || gate.Plays);
        }
        for (var t = 10f; t < 20f; t += 0.1f)
        {
            gate.Step(reached: false, sounds: VoiceGate.Sounds(2f, 0f), now: t);
            Assert.False(gate.Open || gate.Plays);
        }
        // It comes into reach at work: at once.
        gate.Step(true, true, 20f);
        Assert.True(gate.Open && gate.Plays);
        // It stops: open while the echoes ring out, then faded, then its source stopped.
        gate.Step(true, false, 20f + VoiceGate.Lingers - 0.01f);
        Assert.True(gate.Open && gate.Plays);
        gate.Step(true, false, 20f + VoiceGate.Lingers + 0.01f);
        Assert.True(!gate.Open && gate.Plays);
        gate.Step(true, false, 20f + VoiceGate.Lingers + VoiceGate.Fades + 0.01f);
        Assert.False(gate.Open || gate.Plays);
        // It starts again, then goes out of reach or is switched off: faded before its source stops.
        gate.Step(true, true, 30f);
        Assert.True(gate.Open && gate.Plays);
        gate.Step(false, true, 30.1f);
        Assert.True(!gate.Open && gate.Plays);
        gate.Step(false, true, 30f + VoiceGate.Fades + 0.01f);
        Assert.False(gate.Open || gate.Plays);
    }

    [Fact]
    public void A_crawl_and_a_steady_blow_keep_the_voice_open()
    {
        Assert.True(VoiceGate.Sounds(0.01f, 0f));
        Assert.True(VoiceGate.Sounds(-0.01f, 0f));
        Assert.True(VoiceGate.Sounds(0f, 0.01f));
        Assert.False(VoiceGate.Sounds(0f, 0f));
        Assert.False(VoiceGate.Sounds(float.NaN, float.NaN));
    }

    [Fact]
    public void The_voice_has_faded_by_the_time_its_source_stops()
    {
        var voice = new ExhaustVoice(ExhaustSpecs.For(new ChuffEngine().Figures(2, 0.6f, 0.7f, 1)), new ExhaustTuning(), Rate, 7) { Open = 1f };
        var buffer = new float[512];
        var t = 0.0;
        void Run(double seconds)
        {
            for (var end = t + seconds; t < end; t += (double)buffer.Length / Rate)
            {
                voice.Post(new ExhaustDrive { Crank = 2.0 * t % 1.0, TurnsPerSecond = 2f, Cutoff = 0.6f, Chest = 10f, Time = t });
                Array.Fill(buffer, 1f);
                voice.Fill(buffer, 1, t);
            }
        }
        Run(1.0);
        Assert.Contains(buffer, v => v != 0f);
        voice.Open = 0f;
        Run(VoiceGate.Fades);
        Assert.All(buffer, v => Assert.Equal(0f, v));
    }

    [Theory]
    [InlineData(2.0f)]
    [InlineData(-2.0f)]
    public void Guest_24hz_crank_with_crank_clock_stays_phase_locked_and_audible(float turns)
    {
        var spec = new ExhaustSpec
        {
            Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Clearance = 0.09f, NozzleDiameter = 0.15f,
            ChimneyLength = 1.6f, ChimneyDiameter = 0.48f, Superheated = true, SteamTemperature = 330f,
            Gear = new ValveGear { Lap = 1.5f, Lead = 0.25f, ExhaustLap = 0f, PortWidth = 2f }
        };
        var voice = new ExhaustVoice(spec, new ExhaustTuning(), Rate, 7) { Open = 1f };
        var clock = new CrankClock();
        var buffer = new float[512];
        const double netInterval = 1.0 / 24.0;
        double t = 0.0, nextNet = 0.0, maxPhaseError = 0.0, squares = 0.0;
        float replicatedCrank = 0f;
        long samples = 0;

        for (var b = 0; b < Rate * 2 / buffer.Length; b++)
        {
            if (t >= nextNet)
            {
                var raw = (turns * t) % 1.0;
                replicatedCrank = (float)(raw < 0.0 ? raw + 1.0 : raw);
                nextNet += netInterval;
            }
            var stamped = clock.Stamp(replicatedCrank, turns, t);
            voice.Post(new ExhaustDrive
            {
                Crank = replicatedCrank,
                TurnsPerSecond = turns,
                Cutoff = 0.6f,
                Chest = ExhaustVoice.EffectiveChest(10f, 0f, false),
                Time = stamped,
            });
            for (var i = 0; i < buffer.Length; i++) buffer[i] = 1f;
            voice.Fill(buffer, 1, t);
            if (b > Rate / buffer.Length / 2)
            {
                maxPhaseError = Math.Max(maxPhaseError, Math.Abs(voice.PhaseError));
                foreach (var v in buffer) { squares += v * v; samples++; }
            }
            t += buffer.Length / (double)Rate;
        }

        Assert.True(Math.Sqrt(squares / samples) > 0.01, "guest chuff voice should be clearly audible");
        Assert.True(maxPhaseError < 0.025, $"guest 24 Hz crank phase error stayed small (got {maxPhaseError:F4} turns)");
    }
}
