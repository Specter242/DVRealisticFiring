using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

/// <summary>The feed pump's own sound (tracker #122).</summary>
public class FeedPumpVoiceTests
{
    private const int Rate = 48000;
    private readonly ITestOutputHelper output;

    public FeedPumpVoiceTests(ITestOutputHelper output) => this.output = output;

    private static float[] Play(FeedPumpVoice synth, float seconds, Func<float, (float Speed, bool Lost)> at)
    {
        var sound = new float[(int)(seconds * Rate)];
        for (var i = 0; i < sound.Length; i++)
        {
            if (i % 800 == 0)
                (synth.Speed, synth.SuctionLost) = at(i / (float)Rate);
            sound[i] = synth.Next();
        }
        return sound;
    }

    private static float Rms(float[] s, int from = 0)
    {
        double sum = 0;
        for (var i = from; i < s.Length; i++)
            sum += s[i] * (double)s[i];
        return (float)Math.Sqrt(sum / (s.Length - from));
    }

    [Theory]
    [InlineData(FeedHeaterType.Open)]
    [InlineData(FeedHeaterType.Closed)]
    public void ItIsSilentStoppedBoundedRunningAndNeverClicks(FeedHeaterType type)
    {
        var synth = new FeedPumpVoice(FeedPumpClips.BuiltIn, type, Rate);
        Assert.All(Play(synth, 0.5f, _ => (0f, false)), v => Assert.Equal(0f, v));
        var sound = Play(synth, 12f, t => (t < 6f ? t / 3f : t < 9f ? 2.5f : 0f, t >= 6f && t < 9f));
        Assert.All(sound, v => Assert.InRange(v, -1f, 1f));
        // Running and eased, the shriek's own noise aside.
        var jump = 0f;
        for (var i = 1; i < 6 * Rate; i++)
            jump = Math.Max(jump, Math.Abs(sound[i] - sound[i - 1]));
        output.WriteLine($"{type}: rms {Rms(sound):F3}, most {sound.Max(Math.Abs):F2}, largest step {jump:F2}");
        Assert.True(jump < 0.4f, $"a step of {jump:F2}");
    }

    [Theory]
    [InlineData(0.1f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void AWorthingtonThumpsOnceAStrokeBySpeed(float speed)
    {
        var seconds = 30f;
        var pump = new FeedPumpVoice(FeedPumpClips.BuiltIn, FeedHeaterType.Open, Rate);
        Play(pump, seconds, _ => (speed, false));
        var thumps = pump.StrokesBegun;
        var due = FeedPumpVoice.StrokesPerMinute / 60f * speed * seconds;
        Assert.InRange(thumps, due - 1.5f, due + 1f);
    }


    [Fact]
    public void TheTypesDifferTheSuctionLostIsHeardAndTheRecordingsAreWhole()
    {
        Assert.Equal(10, FeedPumpClips.BuiltIn.Strokes.Length);
        Assert.Throws<InvalidDataException>(() => FeedPumpClips.Read(new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 })));
        var worthington = Play(new FeedPumpVoice(FeedPumpClips.BuiltIn, FeedHeaterType.Open, Rate), 20f, _ => (0.6f, false));
        var elesco = Play(new FeedPumpVoice(FeedPumpClips.BuiltIn, FeedHeaterType.Closed, Rate), 10f, _ => (0.6f, false));
        var lost = Play(new FeedPumpVoice(FeedPumpClips.BuiltIn, FeedHeaterType.Closed, Rate), 10f, _ => (2.5f, true));
        output.WriteLine($"power over 1 kHz: Worthington {ShareOver(worthington, 1000f):P0}, Elesco {ShareOver(elesco, 1000f):P0}, suction lost {ShareOver(lost, 1000f):P0}; rms {Rms(worthington):F3}, {Rms(elesco):F3}, {Rms(lost):F3}");
        Assert.True(ShareOver(lost, 1000f) > 2f * ShareOver(elesco, 1000f));
        static float Unevenness(float[] s)
        {
            var parts = s.Skip(Rate).Chunk(Rate / 20).Select(c => Rms(c)).ToArray();
            return parts.Max() / Math.Max(1e-4f, parts.Min());
        }
        Assert.True(Unevenness(worthington) > 4f * Unevenness(elesco), $"{Unevenness(worthington):F1} to {Unevenness(elesco):F1}");
    }

    // The share of the sound's power over a frequency, by a one-pole split twice over.
    private static float ShareOver(float[] s, float hz)
    {
        float a = 0f, b = 0f;
        double high = 0, all = 0;
        for (var i = 0; i < s.Length; i++)
        {
            a += (s[i] - a) * Math.Min(1f, 2f * MathF.PI * hz / Rate);
            b += (a - b) * Math.Min(1f, 2f * MathF.PI * hz / Rate);
            high += (s[i] - b) * (double)(s[i] - b);
            all += s[i] * (double)s[i];
        }
        return (float)(high / all);
    }

    [Fact]
    public void SamplesForTheOwnersEar()
    {
        var folder = Environment.GetEnvironmentVariable("RF_PUMP_SAMPLES");
        if (string.IsNullOrEmpty(folder))
            return;
        foreach (var type in new[] { FeedHeaterType.Open, FeedHeaterType.Closed })
        {
            // Opened, up to full, eased, light feeding, the suction lost, shut: as the game's volumes have it, evened up to hear.
            var s = Play(new FeedPumpVoice(FeedPumpClips.BuiltIn, type, Rate), 34f, t =>
                t < 1f ? (0f, false) : t < 5f ? ((t - 1f) / 4f * 0.5f, false) : t < 11f ? (0.5f, false) : t < 17f ? (1f, false)
                : t < 23f ? (0.15f, false) : t < 30f ? (0.15f + (t - 23f) / 3f * 2.3f < 2.5f ? 0.15f + (t - 23f) / 3f * 2.3f : 2.5f, true) : (Math.Max(0f, 2.5f - (t - 30f) * 1.5f), false));
            using var w = new BinaryWriter(File.Create(Path.Combine(folder, $"in-mod-{(type == FeedHeaterType.Open ? "worthington" : "elesco")}.wav")));
            w.Write("RIFF"u8); w.Write(36 + s.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(s.Length * 2);
            foreach (var v in s)
                w.Write((short)(v / 3f * short.MaxValue));
        }
    }
}
