using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class StokerVoiceTests
    {
        private static float[] Ones(int frames, int channels = 2)
        {
            var data = new float[frames * channels];
            for (var i = 0; i < data.Length; i++)
                data[i] = 1f;
            return data;
        }

        private static double RenderSeconds(StokerVoice voice, double seconds, int sampleRate = 24000, int channels = 2)
        {
            const int block = 512;
            var total = (int)(seconds * sampleRate);
            var sumSq = 0.0;
            var count = 0;
            while (count < total)
            {
                var frames = Math.Min(block, total - count);
                var data = Ones(frames, channels);
                voice.Fill(data, channels);
                for (var i = 0; i < data.Length; i++)
                {
                    Assert.False(float.IsNaN(data[i]) || float.IsInfinity(data[i]));
                    Assert.InRange(data[i], -1f, 1f);
                    sumSq += data[i] * data[i];
                }
                count += frames;
            }
            return Math.Sqrt(sumSq / Math.Max(1, count * channels));
        }

        [Fact]
        public void ClosedOrStoppedVoiceIsSilent()
        {
            var voice = new StokerVoice(24000, 7);
            voice.Open = 0f;
            voice.Set(0.5f, 1.5f, 1.25f, 2.5f, false);
            var rms = RenderSeconds(voice, 0.25);
            Assert.Equal(0.0, rms, 6);
            Assert.Equal(0, voice.BeatsBegun);

            voice.Open = 1f;
            voice.Set(0f, 1.5f, 0f, 2.5f, false);
            Assert.Equal(0.0, RenderSeconds(voice, 0.25), 6);
        }

        [Fact]
        public void CadenceMatchesFourBeatsPerRevolution()
        {
            var voice = new StokerVoice(24000, 11);
            voice.Open = 1f;
            // 0.5 speed * 1.5 rev/s * 4 beats/rev = 3 beats/s -> ~6 beats in 2 s.
            voice.Set(0.5f, 1.5f, 1.25f, 2.5f, false);
            var rms = RenderSeconds(voice, 2.0);
            Assert.InRange(voice.BeatsBegun, 5, 7);
            Assert.True(rms > 0.01, $"expected audible stoker chug, got rms {rms:F5}");
        }

        [Fact]
        public void FasterSpeedProducesMoreBeatsAndMorePresence()
        {
            var slow = new StokerVoice(24000, 3);
            slow.Open = 1f;
            slow.Set(0.2f, 1.5f, 0.5f, 2.5f, false);
            var slowRms = RenderSeconds(slow, 2.0);

            var fast = new StokerVoice(24000, 3);
            fast.Open = 1f;
            fast.Set(0.9f, 1.5f, 2.25f, 2.5f, false);
            var fastRms = RenderSeconds(fast, 2.0);

            Assert.True(fast.BeatsBegun > slow.BeatsBegun * 3, $"fast {fast.BeatsBegun} vs slow {slow.BeatsBegun}");
            Assert.True(fastRms > slowRms, $"fast rms {fastRms:F4} vs slow rms {slowRms:F4}");
        }

        [Fact]
        public void HeavyLoadSoundsStrongerThanLightLoad()
        {
            var light = new StokerVoice(24000, 5);
            light.Open = 1f;
            light.Set(0.5f, 1.5f, 0.7f, 2.5f, false);
            var lightRms = RenderSeconds(light, 1.5);

            var heavy = new StokerVoice(24000, 5);
            heavy.Open = 1f;
            heavy.Set(0.5f, 1.5f, 2.5f, 2.5f, false);
            var heavyRms = RenderSeconds(heavy, 1.5);

            Assert.True(heavyRms > lightRms * 1.2, $"heavy {heavyRms:F4} vs light {lightRms:F4}");
        }

        [Fact]
        public void JamStopsBeatsImmediatelyAndLeavesSubtleStalledSteamWhenOpen()
        {
            var voice = new StokerVoice(24000, 9);
            voice.Open = 1f;
            voice.Set(0.6f, 1.5f, 1.5f, 2.5f, false);
            RenderSeconds(voice, 1.0);
            var beforeJam = voice.BeatsBegun;
            Assert.True(beforeJam >= 3);

            // Jammed with throttle open (pegged at 10 bar): beats stop, subtle stalled hiss remains.
            voice.Set(0f, 1.5f, 10f, 2.5f, true);
            RenderSeconds(voice, 0.4); // settle transition
            var afterSettle = voice.BeatsBegun;
            var stalledRms = RenderSeconds(voice, 1.0);
            Assert.Equal(afterSettle, voice.BeatsBegun);
            Assert.InRange(stalledRms, 0.002, 0.08);

            // Close throttle while jammed -> fades to silence.
            voice.Set(0f, 1.5f, 0f, 2.5f, true);
            RenderSeconds(voice, 0.6);
            var shutRms = RenderSeconds(voice, 0.25);
            Assert.Equal(0.0, shutRms, 4);
        }

        [Fact]
        public void HandlesNonFiniteInputsSafely()
        {
            var voice = new StokerVoice(24000, 1);
            voice.Open = 1f;
            voice.Set(float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN, false);
            var rms = RenderSeconds(voice, 0.2);
            Assert.Equal(0.0, rms, 6);
        }

        [Fact]
        public void DistributorJetHissGrowsWithPressureAndDoorOpening()
        {
            Assert.Equal(0f, StokerJetHissLevel.Volume(0f, 0f));
            Assert.Equal(0f, StokerJetHissLevel.Volume(float.NaN, 1f));

            var lightShut = StokerJetHissLevel.Volume(2f, 0f);
            var heavyShut = StokerJetHissLevel.Volume(6f, 0f);
            var heavyOpen = StokerJetHissLevel.Volume(6f, 1f);

            Assert.True(lightShut > 0f);
            Assert.True(heavyShut > lightShut);
            Assert.True(heavyOpen > heavyShut * 1.4f);
            Assert.True(StokerJetHissLevel.Pitch(6f) > StokerJetHissLevel.Pitch(1f));
        }
    }
}
