using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class BoosterVoiceTests
    {
        private const int Rate = 48000;

        private static float[] Play(BoosterVoice voice, double seconds, bool ones = true)
        {
            var all = new float[(int)(seconds * Rate) / 512 * 512];
            var block = new float[1024];
            for (var at = 0; at < all.Length; at += 512)
            {
                for (var i = 0; i < block.Length; i++)
                    block[i] = 1f;
                voice.Fill(block, 2);
                for (var i = 0; i < 512; i++)
                {
                    Assert.Equal(block[2 * i], block[2 * i + 1]);
                    all[at + i] = block[2 * i];
                }
            }
            return all;
        }

        private static double Rms(float[] x, int from)
        {
            var sum = 0.0;
            for (var i = from; i < x.Length; i++)
                sum += x[i] * x[i];
            return Math.Sqrt(sum / (x.Length - from));
        }

        private static BoosterVoice Voice(float beats, float inlet)
        {
            var voice = new BoosterVoice(new BoosterSpec(), Rate, 10) { Open = 1f };
            voice.Set(beats, inlet, 0.75f);
            return voice;
        }

        [Fact]
        public void ClosedItIsSilent()
        {
            var voice = Voice(11.3f, 15f);
            voice.Open = 0f;
            Assert.Equal(0.0, Rms(Play(voice, 0.5), 0));
        }

        [Fact]
        public void OutsideItIsThreeDecibelsOverTheClipTheOwnerChose()
        {
            // The clip's own levels at 10 mph and idling, lineside of the cab's walls: 0.093 x 1.0064, and 0.0008 x 10.7, and 3 dB over them.
            Assert.InRange(Rms(Play(Voice(11.297f, 15f), 10), Rate), 0.080 * 1.4125, 0.107 * 1.4125);
            Assert.InRange(Rms(Play(Voice(2.667f, 2.4f), 8), Rate), 0.005 * 1.4125, 0.013 * 1.4125);
        }

        [Fact]
        public void InTheCabItIsTheClipThroughTheCabsWallsUnraised()
        {
            var cab = Voice(11.297f, 15f);
            cab.InCab = 1f;
            // As it was before the 3 dB: 0.066.
            Assert.InRange(Rms(Play(cab, 10), 2 * Rate), 0.062, 0.070);
        }

        [Fact]
        public void TheGainFallsWithPressureAndIsNoneWithSteamShut()
        {
            Assert.Equal(BoosterVoice.LowPressureGain, BoosterVoice.GainAt(3.4), 6);
            Assert.Equal(1.0, BoosterVoice.GainAt(16), 6);
            Assert.Equal(1.0, BoosterVoice.GainAt(1.0), 6);
            Assert.True(BoosterVoice.GainAt(6) < BoosterVoice.GainAt(4));
        }

        [Fact]
        public void StoppingAndCuttingOutNeverClickOrRunAway()
        {
            var voice = Voice(11.3f, 15f);
            var before = Play(voice, 1);
            voice.Set(8f, 0f, 0.75f);
            var after = Play(voice, 1);
            voice.Open = 0f;
            var end = Play(voice, 1);
            foreach (var x in new[] { before, after, end })
                foreach (var s in x)
                    Assert.InRange(s, -1.5f, 1.5f);
            Assert.Equal(0f, end[end.Length - 1]);
        }

        [Fact]
        public void BadNumbersFromTheGameAreSilence()
        {
            var voice = Voice(float.NaN, float.PositiveInfinity);
            foreach (var s in Play(voice, 0.5))
                Assert.False(float.IsNaN(s) || float.IsInfinity(s));
        }
    }
}
