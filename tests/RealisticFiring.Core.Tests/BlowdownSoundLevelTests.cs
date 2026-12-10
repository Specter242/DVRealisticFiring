using System;
using System.Linq;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The blowdown's clip made louder (#213), by the slider's volume (#231).</summary>
    public class BlowdownSoundLevelTests
    {
        private static double Db(double v) => 20 * Math.Log10(v);

        private static double Rms(float[] x) => Math.Sqrt(x.Average(v => (double)v * v));

        // A steam hiss: noise at about the game's clip's level (rms -14.8 dBFS), its peaks near full scale.
        private static float[] Hiss()
        {
            var random = new Random(213);
            var x = new float[48000];
            for (var i = 0; i < x.Length; i++)
            {
                // Sum of uniforms: near-Gaussian, crest about 4.
                var g = 0.0;
                for (var k = 0; k < 12; k++)
                    g += random.NextDouble();
                x[i] = (float)((g - 6.0) * 0.18);
            }
            return x;
        }

        [Fact]
        public void TheHissIsAboutFourDecibelsLouder()
        {
            var x = Hiss();
            var before = Rms(x);
            BlowdownSoundLevel.Apply(x);
            var gained = Db(Rms(x)) - Db(before);
            Assert.InRange(gained, 3.0, 4.0);
        }

        [Fact]
        public void NoSampleReachesFullScale()
        {
            var x = Hiss();
            x[100] = 1f;
            x[200] = -1f;
            var peak = BlowdownSoundLevel.Apply(x);
            Assert.True(peak < 1f);
            Assert.All(x, v => Assert.InRange(v, -1f, 1f));
        }

        // The slider (#231): volume scales the gain before the limiter; 1 is #213's 4 dB.
        [Theory]
        [InlineData(1f, 4f)]
        [InlineData(2f, 10.02f)]
        [InlineData(3f, 13.54f)]
        [InlineData(0.5f, -2.02f)]
        public void TheGainFollowsTheVolume(float volume, float db)
        {
            Assert.Equal(db, BlowdownSoundLevel.GainDb(volume), 2);
        }

        [Fact]
        public void TheDefaultIsLouderThanBefore()
        {
            var before = Hiss();
            var now = Hiss();
            var rms = Rms(before);
            BlowdownSoundLevel.Apply(before);
            var peak = BlowdownSoundLevel.Apply(now, BlowdownSoundLevel.DefaultVolume);
            // The limiter takes some of the 6 dB more; still clearly louder, never at full scale.
            Assert.InRange(Db(Rms(now)) - Db(Rms(before)), 3.0, 6.0);
            Assert.True(peak < 1f);
            Assert.True(Db(Rms(now)) - Db(rms) > 7.0);
        }

        [Fact]
        public void VolumeZeroIsSilent()
        {
            var x = Hiss();
            Assert.Equal(0f, BlowdownSoundLevel.Apply(x, 0f));
            Assert.All(x, v => Assert.Equal(0f, v));
            Assert.True(float.IsNegativeInfinity(BlowdownSoundLevel.GainDb(0f)));
        }

        [Theory]
        [InlineData(-1f, 0f)]
        [InlineData(float.NaN, 0f)]
        [InlineData(2.04f, 2f)]
        [InlineData(9f, 3f)]
        public void TheVolumeStepsByTenths(float volume, float step)
        {
            Assert.Equal(step, BlowdownSoundLevel.Step(volume));
        }

        [Fact]
        public void SilenceStaysSilent()
        {
            var x = new float[64];
            Assert.Equal(0f, BlowdownSoundLevel.Apply(x));
            Assert.All(x, v => Assert.Equal(0f, v));
        }
    }
}
