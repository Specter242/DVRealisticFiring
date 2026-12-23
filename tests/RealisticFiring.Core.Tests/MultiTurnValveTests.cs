using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class MultiTurnValveTests
    {
        [Fact]
        public void DefaultTravelIsTwoFullTurnsInOnePercentSteps()
        {
            var valve = new MultiTurnValve();
            Assert.Equal(720f, valve.TotalDegrees);
            Assert.Equal(101, valve.Notches);
            Assert.Equal(7.2f, valve.StepDegrees, 4);
            Assert.Equal(0f, valve.Value);
            Assert.Equal(0f, valve.UnwrappedDegrees);
            Assert.True(valve.IsAtEnd(false));
            Assert.False(valve.IsAtEnd(true));
        }

        [Fact]
        public void ScrollingSpinsThroughTwoFullRevolutionsWithHardStops()
        {
            var valve = new MultiTurnValve();
            Assert.True(valve.StepNotches(1));
            Assert.Equal(0.01f, valve.Value, 4);
            Assert.Equal(7.2f, valve.UnwrappedDegrees, 3);

            // Half open = 1 full turn (360° -> wraps to 0° on the hinge).
            Assert.True(valve.StepNotches(49));
            Assert.Equal(0.50f, valve.Value, 4);
            Assert.Equal(360f, valve.UnwrappedDegrees, 3);
            Assert.Equal(0f, valve.WrappedHingeAngle, 3);

            // Full open = 2 full turns (720°), and further scroll stops cleanly.
            Assert.True(valve.StepNotches(60));
            Assert.Equal(1f, valve.Value, 4);
            Assert.Equal(720f, valve.UnwrappedDegrees, 3);
            Assert.True(valve.IsAtEnd(true));
            Assert.False(valve.StepNotches(1));

            // Closing back down stops cleanly at 0.
            Assert.True(valve.StepNotches(-200));
            Assert.Equal(0f, valve.Value, 4);
            Assert.Equal(0f, valve.UnwrappedDegrees, 3);
            Assert.True(valve.IsAtEnd(false));
            Assert.False(valve.StepNotches(-1));
        }

        [Fact]
        public void InvertedValveTurnsOppositeSignWhileValueRunsZeroToOne()
        {
            var valve = new MultiTurnValve(invertDirection: true);
            valve.SetValue(0.25f);
            Assert.Equal(180f, valve.UnwrappedDegrees, 3);
            Assert.Equal(-180f, valve.SignedAngle, 3);

            valve.StepNotches(25); // 50% -> -360°
            Assert.Equal(0.50f, valve.Value, 4);
            Assert.Equal(-360f, valve.SignedAngle, 3);
            Assert.Equal(0f, valve.WrappedHingeAngle, 3);
        }

        [Fact]
        public void DraggingClampsAtBothEndsAndSnapsToDetent()
        {
            var valve = new MultiTurnValve();
            Assert.False(valve.DragOpening(-50f));
            Assert.Equal(0f, valve.UnwrappedDegrees);

            // Drag 1.5 turns (540° = 75%).
            for (var i = 0; i < 150; i++)
                valve.DragOpening(MultiTurnValve.DragDegreesPerFeedUnit);
            Assert.Equal(540f, valve.UnwrappedDegrees, 2);
            Assert.Equal(0.75f, valve.Value, 4);

            // Drag far past full open -> hard stop at 720°.
            valve.DragOpening(500f);
            Assert.Equal(720f, valve.UnwrappedDegrees, 3);
            Assert.Equal(1f, valve.Value, 4);

            // Slight off-notch drag snaps cleanly on release.
            valve.DragOpening(-3.0f); // 717°, nearest notch is 100 (720°)
            valve.SnapToNotch();
            Assert.Equal(720f, valve.UnwrappedDegrees, 3);
        }

        [Fact]
        public void PhysicalTrackingUnwrapsSeamlesslyAcrossPlusMinus180()
        {
            var valve = new MultiTurnValve();
            var last = 0f;
            // Spin physically in 30° increments for 2 full revolutions (24 steps = 720°).
            for (var step = 1; step <= 24; step++)
            {
                var raw = MultiTurnValve.Wrap180(step * 30f);
                valve.TrackPhysicalAngle(raw, ref last, out var hitStop);
                Assert.False(hitStop);
            }
            Assert.Equal(720f, valve.UnwrappedDegrees, 2);
            Assert.Equal(1f, valve.Value, 4);

            // Trying to twist past 720° flags hitStop and stays clamped.
            valve.TrackPhysicalAngle(MultiTurnValve.Wrap180(750f), ref last, out var overStop);
            Assert.True(overStop);
            Assert.Equal(720f, valve.UnwrappedDegrees, 2);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AHandTurningPastAStopLeavesTheWheelThereAndTurnsItBackAtOnce(bool inverted)
        {
            var valve = new MultiTurnValve(inverted, MultiTurnValve.BlowerTurns * 360f);
            var opening = inverted ? -5f : 5f;
            for (var degrees = 0; degrees < 900; degrees += 5)
            {
                valve.TurnHinge(opening, out var early);
                Assert.False(early);
            }
            Assert.Equal(1f, valve.Value);

            // Two more turns of the hand: the wheel stays wide open, its stop felt.
            for (var degrees = 0; degrees < 720; degrees += 5)
            {
                Assert.False(valve.TurnHinge(opening, out var stopped));
                Assert.True(stopped);
            }
            Assert.Equal(900f, valve.UnwrappedDegrees, 3);

            // What went past is not owed: turning back closes the valve from the first degree.
            valve.TurnHinge(-opening, out var back);
            Assert.False(back);
            Assert.Equal(895f, valve.UnwrappedDegrees, 3);

            valve.SetValue(0f);
            valve.TurnHinge(-opening, out var shut);
            Assert.True(shut);
            Assert.Equal(0f, valve.UnwrappedDegrees);
        }

        [Fact]
        public void ABadTurnMovesNothing()
        {
            var valve = new MultiTurnValve();
            valve.SetValue(0.5f);
            Assert.False(valve.TurnHinge(float.NaN, out var stopped));
            Assert.False(stopped);
            Assert.Equal(0.5f, valve.Value);
        }

        [Theory]
        [InlineData(30f)]
        [InlineData(-30f)]
        [InlineData(179f)]
        [InlineData(-179f)]
        public void TwistTakesTheTurnAboutTheAxisAlone(float degrees)
        {
            var half = degrees * Math.PI / 360.0;
            float x = 0f, y = (float)Math.Sin(half), z = 0f, w = (float)Math.Cos(half);
            Assert.Equal(degrees, MultiTurnValve.Twist(x, y, z, w, 0f, 1f, 0f), 2);
            // The same rotation written the other way round, and about the axis's other end.
            Assert.Equal(degrees, MultiTurnValve.Twist(-x, -y, -z, -w, 0f, 1f, 0f), 2);
            Assert.Equal(-degrees, MultiTurnValve.Twist(x, y, z, w, 0f, -1f, 0f), 2);
            // Tilting the wrist about another axis turns no wheel.
            Assert.Equal(0f, MultiTurnValve.Twist(x, y, z, w, 1f, 0f, 0f), 2);
        }

        [Fact]
        public void AOneTurnTwistFromADistanceIsTheWholeTravel() =>
            Assert.Equal(360f, MultiTurnValve.TwistDegreesPerStep * (MultiTurnValve.DefaultNotches - 1), 3);

        [Fact]
        public void WrapAndDeltaAngleHandleAllSeams()
        {
            Assert.Equal(0f, MultiTurnValve.Wrap180(0f), 4);
            Assert.Equal(180f, MultiTurnValve.Wrap180(180f), 4);
            Assert.Equal(180f, MultiTurnValve.Wrap180(-180f), 4);
            Assert.Equal(-170f, MultiTurnValve.Wrap180(190f), 4);
            Assert.Equal(170f, MultiTurnValve.Wrap180(-190f), 4);
            Assert.Equal(0f, MultiTurnValve.Wrap180(720f), 4);

            Assert.Equal(10f, MultiTurnValve.DeltaAngle(175f, -175f), 4);
            Assert.Equal(-10f, MultiTurnValve.DeltaAngle(-175f, 175f), 4);
        }

        [Fact]
        public void TwoAndAHalfTurnValveSpins900DegreesInOnePercentSteps()
        {
            var valve = new MultiTurnValve(false, MultiTurnValve.BlowerTurns * 360f, MultiTurnValve.DefaultNotches);
            Assert.Equal(900f, valve.TotalDegrees);
            Assert.Equal(9f, valve.StepDegrees, 4);
            valve.StepNotches(50);
            Assert.Equal(0.50f, valve.Value, 4);
            Assert.Equal(450f, valve.UnwrappedDegrees, 3);
            Assert.Equal(90f, valve.WrappedHingeAngle, 3);
            valve.StepNotches(50);
            Assert.Equal(1f, valve.Value, 4);
            Assert.Equal(900f, valve.UnwrappedDegrees, 3);
            Assert.Equal(180f, valve.WrappedHingeAngle, 3);
        }
    }
}
