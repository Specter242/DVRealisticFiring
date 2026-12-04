using System.Collections.Generic;
using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class ThinCoalTests
    {
        [Fact]
        public void BareBarsHaveNoCoalAndNoSpotShows()
        {
            Assert.Equal(0f, ThinCoal.Mean(0f));
            for (var rank = 0f; rank <= 1f; rank += 0.05f)
                Assert.Equal(0f, ThinCoal.At(ThinCoal.Cover(0f), rank));
        }

        [Fact]
        public void TheScatterThinsOutWithMass()
        {
            var shown = -1f;
            foreach (var share in new[] { 0.005f, 0.015f, 0.025f, 0.05f, 0.1f, 0.15f, 0.16f })
            {
                var sum = 0f;
                for (var i = 0; i < 200; i++)
                    sum += ThinCoal.At(ThinCoal.Cover(share), (i + 0.5f) / 200f);
                Assert.True(sum > shown && sum > 0f);
                shown = sum;
            }
            Assert.Equal(200f, shown, 3);
        }

        [Fact]
        public void NothingStepsFromEmptyToDeep()
        {
            var last = 0f;
            for (var share = 0f; share <= 2f; share += 0.001f)
            {
                var mean = ThinCoal.Mean(share);
                Assert.InRange(mean - last, 0f, 0.0031f);
                last = mean;
            }
        }

        [Fact]
        public void AFullCoverStandsAsDeepAsItsCoal()
        {
            Assert.Equal(0.5f, ThinCoal.Mean(0.5f), 5);
            Assert.Equal(ThinCoal.Deepest, ThinCoal.Mean(3f), 5);
        }

        [Fact]
        public void ThinCoalLiesOnTheFloorAndADeepBedIsWhereItWas()
        {
            Assert.Equal(0f, ThinCoal.OverFloor(0f, 0.05f));
            Assert.Equal(0.8f, ThinCoal.OverFloor(0.8f, 0f), 5);
            Assert.Equal(0.85f, 0.05f + ThinCoal.OverFloor(0.8f, 0.05f), 5);
            Assert.Equal(0f, ThinCoal.OverFloor(0.8f, 1f));
            var last = 0f;
            for (var h = 0f; h < 1.6f; h += 0.01f)
            {
                var top = h + ThinCoal.OverFloor(0.6f, h);
                Assert.True(top >= last - 1e-5f);
                last = top;
            }
        }

        [Fact]
        public void TheFloorIsTheLowestSurfaceWithItsThickness()
        {
            Assert.Null(ThinCoal.FloorOf(new List<float>()));
            Assert.Equal(0.02f, ThinCoal.FloorOf(new List<float> { 0.77f, 0.02f }));
            Assert.Equal(0.05f, ThinCoal.FloorOf(new List<float> { 0.05f, 0.01f, 0.4f }));
        }

        [Fact]
        public void AHoppersWallsDoNotLiftTheCoal()
        {
            // The Hudson's, across: 32 11 7 7 7 7 11 32 cm in a 25 cm pile.
            var row = new[] { 1.28f, 0.44f, 0.28f, 0.28f, 0.28f, 0.28f, 0.44f, 1.28f };
            var floor = new float[8 * 4];
            for (var i = 0; i < floor.Length; i++)
                floor[i] = row[i % 8];
            floor[10] = float.NaN;
            ThinCoal.Settle(floor, 8, 4);
            Assert.Equal(0.28f, floor[3], 3);
            Assert.Equal(0.44f, floor[1], 3);
            Assert.All(floor, f => Assert.InRange(f, 0f, 0.8f));
            Assert.Equal(floor[8], floor[15], 3);
        }
    }
}
