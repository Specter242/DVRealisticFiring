using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class FineScrollTests
    {
        [Fact]
        public void OneClickIsOneStepHoweverManyPhysicsStepsItLasts()
        {
            var scroll = new FineScroll();
            Assert.Equal(1, scroll.Take(10f, 1));
            Assert.Equal(0, scroll.Take(10.01f, 1));
            Assert.Equal(2, scroll.Take(10.02f, 1));
            Assert.Equal(1, scroll.Take(10.5f, 1));
            Assert.Equal(-1, scroll.Take(11f, -1));
        }

        [Fact]
        public void SlowClicksNeverSpeedUp()
        {
            var scroll = new FineScroll();
            for (var i = 0; i < 20; i++)
                Assert.Equal(1, scroll.Take(i * 0.40f, 1));
        }

        [Fact]
        public void ASpinOrAHeldKeyCrossesTheWholeTravelQuickly()
        {
            foreach (var period in new[] { 0.05f, 0.0625f, 0.125f, 0.25f })
            {
                var scroll = new FineScroll();
                var moved = 0;
                var events = 0;
                while (moved < 100)
                {
                    moved += scroll.Take(events * period, 1);
                    events++;
                }
                Assert.InRange(events, 15, 25);
            }
        }

        [Fact]
        public void TurningBackOrPausingBeginsAgainAtOneStep()
        {
            var scroll = new FineScroll();
            for (var i = 0; i < 12; i++)
                scroll.Take(i * 0.1f, 1);
            Assert.Equal(-1, scroll.Take(1.2f, -1));
            for (var i = 0; i < 12; i++)
                scroll.Take(1.3f + i * 0.1f, -1);
            Assert.Equal(-1, scroll.Take(3f, -1));
        }

        [Fact]
        public void EveryScrollCountsOnlyAsItsWay()
        {
            Assert.Equal(0, new FineScroll().Take(1f, 0));
            Assert.Equal(1, new FineScroll().Take(0f, 5));
        }
    }
}
