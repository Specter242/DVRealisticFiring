using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The steam chest gauge drifting (#188).</summary>
    public class DriftGaugeTests
    {
        private const float FastDraw = 0.2f;
        private const float SlowDraw = 0.05f;
        private const float Speed = 12.5f;
        private const float Hooked = 0.3f;
        private const float Boiler = 14f;

        private static float Psi(DriftFittings fittings, float draw) =>
            (Drifting.GaugeChest(Drifting.State(0f, Hooked, Speed, draw, Drifting.ValveSteam(fittings.Valve, Boiler), fittings), 1f) - 1f) * 14.5038f;

        [Fact]
        public void BareEngineReadsZeroOnThePin()
        {
            var state = Drifting.State(0f, Hooked, Speed, FastDraw, 0f, DriftFittings.None);
            Assert.Equal(Drifting.ChestVacuum, state.Chest);
            Assert.Equal(0f, Psi(DriftFittings.None, FastDraw));
        }

        [Fact]
        public void SniftingValvesReadZero() => Assert.Equal(0f, Psi(new DriftFittings(true, false, 0f), FastDraw));

        [Fact]
        public void TheValveAloneAtSpeedFallsShortAndReadsZero() =>
            Assert.Equal(0f, Psi(new DriftFittings(true, false, 1f), FastDraw));

        [Fact]
        public void HalfOpenDriftingSlowlyShowsAFewPsi() =>
            Assert.InRange(Psi(new DriftFittings(true, false, GlobeValve.BevelDisc.LiftForFlow(0.5f)), SlowDraw), 1f, 5f);

        [Fact]
        public void WideOpenDriftingSlowlyReadsItsMost() =>
            Assert.Equal((Drifting.MaxChest - 1f) * 14.5038f, Psi(new DriftFittings(true, false, 1f), SlowDraw), 3);

        [Fact]
        public void ByPassValvesLetTheValveFillThemAtSpeed()
        {
            var halfFlow = GlobeValve.BevelDisc.LiftForFlow(0.5f);
            Assert.Equal(0f, Psi(new DriftFittings(true, false, halfFlow), FastDraw));
            Assert.InRange(Psi(new DriftFittings(true, true, halfFlow), FastDraw), 4f, 10f);
            Assert.InRange(Psi(new DriftFittings(true, true, 1f), FastDraw), 14f, 14.6f);
        }

        [Fact]
        public void SteamLeftFromTheThrottleStillShows()
        {
            var state = Drifting.State(0f, Hooked, Speed, FastDraw, 0f, DriftFittings.None);
            Assert.Equal(6f, Drifting.GaugeChest(state, 6f));
        }

        [Fact]
        public void NotDriftingReadsTheChest()
        {
            Assert.Equal(9f, Drifting.GaugeChest(DriftState.NotDrifting, 9f));
            var standing = Drifting.State(0f, Hooked, 0f, FastDraw, Drifting.ValveSteam(1f, 14f), new DriftFittings(true, false, 1f));
            Assert.Equal(1f, Drifting.GaugeChest(standing, 1f));
            Assert.Equal(1f, Drifting.GaugeChest(DriftState.NotDrifting, float.NaN));
        }

        [Fact]
        public void NeedleFollowsInAboutASecond()
        {
            var needle = 1f;
            for (var i = 0; i < 50; i++)
                needle = Drifting.Needle(needle, 2f, 0.02f);
            Assert.InRange(needle, 1.8f, 1.9f);
            Assert.Equal(1.5f, Drifting.Needle(1.5f, 2f, 0f));
            Assert.Equal(2f, Drifting.Needle(float.NaN, 2f, 0.02f));
        }
    }
}
