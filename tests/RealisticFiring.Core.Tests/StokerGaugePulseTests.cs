using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class StokerGaugePulseTests
    {
        [Fact]
        public void StoppedOrJammedNeedleStaysSteadyAtMeanPressure()
        {
            var pulse = new StokerGaugePulse();
            for (var i = 0; i < 60; i++)
                Assert.Equal(0f, pulse.Sample(1f / 60f, 0f, 0f));

            for (var i = 0; i < 60; i++)
                Assert.Equal(11.5f, pulse.Sample(1f / 60f, 11.5f, 0f, jammed: true), 4);
        }

        [Fact]
        public void SlowCruiseHasVisibleSymmetricKickAroundMean()
        {
            var pulse = new StokerGaugePulse();
            const float mean = 0.5f; // ~20% feed on 2.5 bar working pressure
            var min = float.MaxValue;
            var max = float.MinValue;
            var sum = 0.0;
            const int warmup = 60;
            const int samples = 300; // 5 s at 60 Hz (complete revolutions at 0.3 rev/s)

            for (var i = 0; i < warmup + samples; i++)
            {
                var v = pulse.Sample(1f / 60f, mean, 0.2f);
                Assert.True(v >= 0f);
                if (i >= warmup)
                {
                    min = Math.Min(min, v);
                    max = Math.Max(max, v);
                    sum += v;
                }
            }

            var swing = max - min;
            Assert.True(swing >= 0.20f, $"expected clearly visible needle kick at 20% feed, got {swing:F3} bar");
            Assert.InRange(sum / samples, mean - 0.04, mean + 0.04);
        }

        [Fact]
        public void HeavyLoadKicksHarderThanLightLoad()
        {
            float MeasureSwing(float meanPressure)
            {
                var pulse = new StokerGaugePulse();
                var min = float.MaxValue;
                var max = float.MinValue;
                for (var i = 0; i < 240; i++)
                {
                    var v = pulse.Sample(1f / 60f, meanPressure, 0.4f);
                    if (i >= 60)
                    {
                        min = Math.Min(min, v);
                        max = Math.Max(max, v);
                    }
                }
                return max - min;
            }

            var light = MeasureSwing(0.6f);
            var heavy = MeasureSwing(2.2f);
            Assert.True(heavy > light * 1.3f, $"heavy swing {heavy:F3} vs light swing {light:F3}");
        }

        [Fact]
        public void JamDecaysPulsationSmoothlyToLockedPeggedReading()
        {
            var pulse = new StokerGaugePulse();
            for (var i = 0; i < 60; i++)
                pulse.Sample(1f / 60f, 1.5f, 0.6f);
            Assert.True(pulse.Amplitude > 0.1f);

            // Jam mid-run: amplitude decays smoothly to 0 and needle locks at stalled pressure.
            var last = 0f;
            for (var i = 0; i < 60; i++)
                last = pulse.Sample(1f / 60f, 12f, 0f, jammed: true);
            Assert.Equal(0f, pulse.Amplitude, 3);
            Assert.Equal(12f, last, 3);
        }

        [Fact]
        public void NonFiniteInputsAreHandledSafely()
        {
            var pulse = new StokerGaugePulse();
            var v = pulse.Sample(float.NaN, float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.NaN, false);
            Assert.Equal(0f, v);
        }
    }
}
