using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class FeedPumpGaugePulseTests
    {
        [Fact]
        public void OffAndLostSuctionStayDeadFlatAtMeanPressure()
        {
            var pulse = new FeedPumpGaugePulse();
            for (var i = 0; i < 60; i++)
            {
                Assert.Equal(0.6f, pulse.Sample(0.05f, 0.6f, 0f, FeedPumpState.Off), 4);
                Assert.Equal(0.05f, pulse.Sample(0.05f, 0.05f, 1.5f, FeedPumpState.LostSuction), 4);
            }
            Assert.Equal(0f, pulse.Amplitude);
        }

        [Fact]
        public void FeedingPulsesAtExactWorthingtonStrokeCadence()
        {
            var pulse = new FeedPumpGaugePulse();
            // Warm up amplitude envelope.
            for (var i = 0; i < 20; i++)
                pulse.Sample(0.02f, 1.2f, 1f, FeedPumpState.Feeding);

            var min = float.MaxValue;
            var max = float.MinValue;
            var crossings = 0;
            var prev = 0f;
            const float dt = 0.01f;
            const float duration = 6f;
            var steps = (int)(duration / dt);
            for (var i = 0; i < steps; i++)
            {
                var reading = pulse.Sample(dt, 1.2f, 1f, FeedPumpState.Feeding);
                min = Math.Min(min, reading);
                max = Math.Max(max, reading);
                var diff = reading - 1.2f;
                if (i > 0 && prev <= 0f && diff > 0f)
                    crossings++;
                prev = diff;
            }

            // 44 strokes/min * 6 s = 4.4 cycles -> 4 or 5 upward crossings.
            Assert.InRange(crossings, 4, 5);
            Assert.True(max - min >= 0.35f, $"expected clearly readable swing on 5-bar dial, got {max - min:F3}");
            Assert.True(min >= 0f);
        }

        [Fact]
        public void ChokedStrokesSlowerThanFullFeedAndRacingFluttersFaster()
        {
            var choked = new FeedPumpGaugePulse();
            var full = new FeedPumpGaugePulse();
            var racing = new FeedPumpGaugePulse();

            int CountUpwardCrossings(FeedPumpGaugePulse p, float mean, float speed, FeedPumpState state)
            {
                for (var i = 0; i < 20; i++)
                    p.Sample(0.02f, mean, speed, state);
                var count = 0;
                var prev = 0f;
                for (var i = 0; i < 1000; i++)
                {
                    var d = p.Sample(0.01f, mean, speed, state) - mean;
                    if (i > 0 && prev <= 0f && d > 0f)
                        count++;
                    prev = d;
                }
                return count;
            }

            var chokedCrossings = CountUpwardCrossings(choked, 1.0f, 0.5f, FeedPumpState.Choked);
            var fullCrossings = CountUpwardCrossings(full, 1.2f, 1.0f, FeedPumpState.Feeding);
            var racingCrossings = CountUpwardCrossings(racing, 1.1f, 1.8f, FeedPumpState.Racing);

            Assert.True(chokedCrossings < fullCrossings, $"choked ({chokedCrossings}) should beat slower than full ({fullCrossings})");
            Assert.True(racingCrossings > fullCrossings, $"racing ({racingCrossings}) should flutter faster than full ({fullCrossings})");
        }

        [Fact]
        public void NeverReturnsNegativeOrNonFiniteValues()
        {
            var pulse = new FeedPumpGaugePulse();
            Assert.Equal(0f, pulse.Sample(float.NaN, float.NaN, float.NaN, FeedPumpState.Feeding));
            Assert.Equal(0f, pulse.Sample(0.02f, -5f, 1f, FeedPumpState.Feeding));
            for (var i = 0; i < 100; i++)
            {
                var v = pulse.Sample(0.02f, 0.10f, 1f, FeedPumpState.Feeding);
                Assert.True(!float.IsNaN(v) && !float.IsInfinity(v) && v >= 0f);
            }
        }
    }
}
