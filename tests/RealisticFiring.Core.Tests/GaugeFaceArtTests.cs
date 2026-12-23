using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public sealed class GaugeFaceArtTests
    {
        private static float LuminanceAt(byte[] px, int size, float nx, float ny)
        {
            var x = Math.Max(0, Math.Min(size - 1, (int)Math.Round((nx * 0.5f + 0.5f) * (size - 1))));
            var y = Math.Max(0, Math.Min(size - 1, (int)Math.Round((ny * 0.5f + 0.5f) * (size - 1))));
            var i = (y * size + x) * 4;
            return (0.299f * px[i] + 0.587f * px[i + 1] + 0.114f * px[i + 2]) / 255f;
        }

        [Fact]
        public void RenderPixels_ProducesDeterministicAgedDialWithDarkerRim()
        {
            var start = -2.3561945f; // -135 deg (7:30 clock position)
            var sweep = -4.7123890f; // -270 deg clockwise to 4:30
            var a = GaugeFaceArt.RenderPixels(128, 7f, 1f, start, sweep, seed: 42);
            var b = GaugeFaceArt.RenderPixels(128, 7f, 1f, start, sweep, seed: 42);
            var c = GaugeFaceArt.RenderPixels(128, 7f, 1f, start, sweep, seed: 99);

            Assert.Equal(128 * 128 * 4, a.Length);
            Assert.Equal(a, b);
            Assert.NotEqual(a, c);

            // Inner clean enamel should be visibly brighter than the soot-darkened outer bezel rim.
            var innerLum = LuminanceAt(a, 128, 0.2f, 0.2f);
            var rimLum = LuminanceAt(a, 128, 0.97f, 0.0f);
            Assert.True(innerLum > rimLum + 0.20f, $"Expected rim ({rimLum:F3}) darker than inner dial ({innerLum:F3})");
        }

        [Fact]
        public void RenderPixels_SharedOverTheCores_IsTheSameToTheByte() =>
            Assert.Equal(GaugeFaceArt.RenderPixels(256, 25f, 5f, -2.36f, -4.71f, seed: 42),
                GaugeFaceArt.RenderPixels(256, 25f, 5f, -2.36f, -4.71f, seed: 42, everyCore: true));

        [Fact]
        public void RenderPixels_DrawsMajorAndMinorHatchMarksAtExpectedAngles()
        {
            const int size = 256;
            // 0 at -135 deg, 6 bar at +135 deg (clockwise sweep = -270 deg; 3 bar sits straight up at +90 deg).
            var start = -2.3561945f;
            var sweep = -4.7123890f;
            var px = GaugeFaceArt.RenderPixels(size, 6f, 1f, start, sweep, seed: 7);

            // Major tick at 3 bar (top: nx=0, ny=+0.80) should be dark ink; gap between major ticks at r=0.76 should be light enamel.
            var onMajorTick = LuminanceAt(px, size, 0f, 0.78f);
            var betweenTicks = LuminanceAt(px, size, (float)Math.Cos(Math.PI * 0.5 - 0.14) * 0.76f, (float)Math.Sin(Math.PI * 0.5 - 0.14) * 0.76f);
            Assert.True(onMajorTick < 0.25f, $"Major tick at 3 bar should be dark ink, got {onMajorTick:F3}");
            Assert.True(betweenTicks > onMajorTick + 0.30f, $"Enamel between ticks ({betweenTicks:F3}) should contrast sharply with major tick ({onMajorTick:F3})");

            // Dead bottom arc (outside the 270 deg sweep, at -90 deg) should have no sharp ink tick dip.
            var deadBottom = LuminanceAt(px, size, 0f, -0.78f);
            var deadNeighbor = LuminanceAt(px, size, (float)Math.Cos(-Math.PI * 0.5 + 0.08) * 0.78f, (float)Math.Sin(-Math.PI * 0.5 + 0.08) * 0.78f);
            Assert.True(deadBottom > 0.30f, $"Dead bottom arc should stay un-inked enamel, got {deadBottom:F3}");
            Assert.True(Math.Abs(deadBottom - deadNeighbor) < 0.15f, $"Dead bottom arc should have no tick edge ({deadBottom:F3} vs {deadNeighbor:F3})");
        }
    }
}
