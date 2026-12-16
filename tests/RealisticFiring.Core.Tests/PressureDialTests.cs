namespace RealisticFiring.Core.Tests
{
    public class PressureDialTests
    {
        [Fact]
        public void EachPrintedScaleCoversTheMetricRangeAndUsesActualPsi()
        {
            Check(PressureDial.Stoker, 7, 1, 120, 20);
            Check(PressureDial.FrontJets, 5, 1, 80, 20);
            Check(PressureDial.Fines, 5, 1, 80, 20);
            Check(PressureDial.FeedPump, 5, 1, 80, 20);
            Check(PressureDial.Feedwater, 30, 5, 500, 100);
            Check(PressureDial.Booster, 25, 5, 400, 100);
            Check(PressureDial.Atomizer, 18, 3, 300, 50);
            Check(PressureDial.Chest(18), 18, 3, 300, 50);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void FrontJetLegendKeepsBothHandColors(bool imperial)
        {
            var pixels = PressureDial.FrontJets.Render(128, imperial, -.75f * MathF.PI, -1.5f * MathF.PI);
            var colors = Enumerable.Range(0, pixels.Length / 4).Select(i => (R: pixels[i * 4], B: pixels[i * 4 + 2]));
            Assert.Contains(colors, c => c.R > c.B + 100);
            Assert.Contains(colors, c => c.B > c.R + 100);
        }

        private static void Check(PressureDial dial, int bar, int barStep, int psi, int psiStep)
        {
            var metric = dial.For(false);
            var imperial = dial.For(true);
            Assert.Equal(("bar", (float)bar, (float)barStep), (metric.Unit, metric.Max, metric.Step));
            Assert.Equal(("PSI", (float)psi, (float)psiStep), (imperial.Unit, imperial.Max, imperial.Step));
            Assert.True(imperial.FullScaleBar >= metric.FullScaleBar);
            Assert.Equal(1f, metric.Fraction(bar));
            Assert.Equal(14.5037738f / psi, imperial.Fraction(1), 6);
            Assert.Equal(-135f, imperial.Angle(-1, -135, 135));
            Assert.Equal(135f, imperial.Angle(100, -135, 135));
            for (var tick = 0; tick <= psi; tick += psiStep)
            {
                var expected = -135 + 270f * tick / psi;
                var angle = imperial.Angle(tick / 14.5037738f, -135, 135);
                Assert.InRange(Math.Abs(expected - angle), 0f, 0.0001f);
            }
        }
    }
}
