using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class ShovelThrowTests
    {
        // A grate Length by Width, m, its bed Depth deep and falling Slope degrees from the door to the front, the
        // firehole's middle Drop over the grate at the door and Back short of the bed.
        private sealed class Box
        {
            public float Width = 1.05f, Length = 2.02f, Depth = 0.3f, Slope = 6.9f, Drop = 0.33f, Back = 0.12f;
            public Func<float, float, float> Coal = (across, along) => 0.4f;

            // Meters in the cab (right, up, ahead) as shares of the bed's box.
            public CarPoint Share(float x, float y, float z)
            {
                var a = Slope * Math.PI / 180.0;
                double up = y * Math.Cos(a) + z * Math.Sin(a), ahead = z * Math.Cos(a) - y * Math.Sin(a);
                return new CarPoint(x / Width, (float)(up / Depth), (float)(ahead / Length));
            }

            public GrateZone Throw(float ahead, float aside, float fromMiddle = 0f)
            {
                CarPoint At(float x) { var p = Share(x, Drop, -Back); return new CarPoint(p.X + 0.5f, p.Y, p.Z); }
                var gravity = Share(0f, -9.81f, 0f);
                var launch = ShovelThrow.Launch(ahead, aside, At(0f), Share(0f, 0f, 1f), Share(1f, 0f, 0f), gravity, Coal(0.5f, ShovelThrow.FrontRow));
                var (across, along) = ShovelThrow.Landing(At(fromMiddle), launch, gravity, Coal);
                return DoorAim.ZoneFor(across, along);
            }
        }

        public static TheoryData<float, float, float, float, float> Boxes => new TheoryData<float, float, float, float, float>
        {
            // Width, length, bed depth, slope, hole over the grate: the S282 with a bed taken shallow, middling and
            // deep; the S060; and a long, wide box.
            { 1.05f, 2.02f, 0.15f, 6.9f, 0.33f },
            { 1.05f, 2.02f, 0.3f, 6.9f, 0.33f },
            { 1.05f, 2.02f, 0.5f, 6.9f, 0.33f },
            { 0.93f, 1.66f, 0.3f, 0f, 0.4f },
            { 2.4f, 3.2f, 0.3f, 3f, 0.5f },
        };

        [Theory]
        [MemberData(nameof(Boxes))]
        public void TheSwingsSpeedSetsHowFarItGoesAndItsSideTheColumn(float width, float length, float depth, float slope, float drop)
        {
            // Fires up to 0.2 m deep; one heaped to the hole stops a middling throw short, as it should.
            foreach (var fire in new[] { 0f, 0.1f, 0.2f })
            {
                var coal = fire / depth;
                var box = new Box { Width = width, Length = length, Depth = depth, Slope = slope, Drop = drop, Coal = (across, along) => coal };
                Assert.Equal(GrateZone.UnderDoor, box.Throw(0f, 0f));
                Assert.Equal(GrateZone.UnderDoor, box.Throw(0.6f, 0f));
                Assert.Equal(GrateZone.Center, box.Throw(1.5f, 0f));
                Assert.Equal(GrateZone.Front, box.Throw(ShovelThrow.FrontSwing, 0f));
                Assert.Equal(GrateZone.Front, box.Throw(4f, 0f));
                Assert.Equal(GrateZone.FrontLeft, box.Throw(ShovelThrow.FrontSwing, -ShovelThrow.SideSwing));
                Assert.Equal(GrateZone.FrontRight, box.Throw(ShovelThrow.FrontSwing, ShovelThrow.SideSwing));
                Assert.Equal(GrateZone.MidLeft, box.Throw(1.5f, -ShovelThrow.SideSwing));
                Assert.Equal(GrateZone.BackRight, box.Throw(0.6f, ShovelThrow.SideSwing));
            }
        }

        [Fact]
        public void AHeapByTheDoorStopsAWeakThrowButNotAHardOne()
        {
            var box = new Box { Coal = (across, along) => along < 0.33f ? 0.95f : 0.4f };
            Assert.Equal(GrateZone.UnderDoor, box.Throw(1.1f, 0f));
            Assert.Equal(GrateZone.Front, box.Throw(ShovelThrow.FrontSwing, 0f));
        }

        [Fact]
        public void BadNumbersThrowNothing()
        {
            var one = new CarPoint(1f, 0f, 1f);
            var none = ShovelThrow.Launch(float.NaN, float.PositiveInfinity, default, one, one, new CarPoint(0f, -9f, 0f), 0f);
            Assert.Equal(0f, none.X);
            Assert.Equal(0f, none.Z);
            Assert.Equal(0f, ShovelThrow.Launch(3f, 0f, default, one, one, default, 0f).Z);
        }

        // The door is 2 m ahead (z) of where the swing starts, at rest.
        private static CarPoint Swing(int hz, Func<float, float> ahead, float seconds, float aside = 0f)
        {
            var swing = new ShovelSwing();
            for (var i = 0; i <= seconds * hz; i++)
            {
                var t = (float)i / hz;
                swing.Track(t, new CarPoint(aside * t, 0f, ahead(t)));
                swing.Track(t, new CarPoint(9f, 9f, 9f)); // The same frame again counts for nothing.
            }
            return swing.Release(new CarPoint(0f, 0f, 1f));
        }

        [Theory]
        [InlineData(45)]
        [InlineData(72)]
        [InlineData(90)]
        [InlineData(120)]
        public void TheSwingIsMeasuredAlikeAtAnyFrameRate(int hz)
        {
            var steady = Swing(hz, t => 2f * t, 0.5f, aside: -1f);
            Assert.InRange(steady.Z, 1.95f, 2.05f);
            Assert.InRange(steady.X, -1.05f, -0.95f);
            // Slowing hard over the last tenth of a second, as an arm does at the door: the swing before it counts.
            var slowing = Swing(hz, t => t < 0.4f ? 2.5f * t : 1f + 0.3f * (t - 0.4f), 0.5f);
            Assert.InRange(slowing.Z, 2.2f, 2.55f);
            // Held still at the door for longer than that, it drops.
            Assert.InRange(Swing(hz, t => t < 0.4f ? 2.5f * t : 1f, 0.8f).Z, 0f, 0.1f);
            // Drawn back, it goes nowhere.
            Assert.Equal(0f, Swing(hz, t => -2f * t, 0.5f).Z);
        }

        [Fact]
        public void LostTrackingAndLettingGoAreNoSwing()
        {
            var forward = new CarPoint(0f, 0f, 1f);
            var swing = new ShovelSwing();
            swing.Track(0f, default);
            swing.Track(0.01f, new CarPoint(0f, 0f, 1f)); // 100 m/s
            Assert.Equal(0f, swing.Release(forward).Z);
            swing.Track(0.02f, new CarPoint(0f, 0f, 1.02f));
            Assert.True(swing.Release(forward).Z > 0f);
            swing.Track(1f, new CarPoint(0f, 0f, 1.5f)); // A second's hitch.
            Assert.Equal(0f, swing.Release(forward).Z);
            swing.Track(1.01f, new CarPoint(0f, 0f, 1.52f));
            swing.Reset();
            Assert.Equal(0f, swing.Release(forward).Z);
        }
    }
}
