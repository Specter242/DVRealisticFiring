using System;
using Xunit;

namespace RealisticFiring.Core.Tests;

public class BoilerTiltTests
{
    private const float S060 = 4.6f / 1.25f, S282 = 8.8f / 1.7f;

    // The barrel cut into thin slices along its length, each filled to one level surface: what the closed form should give.
    private static float Sliced(float fill, float grade, float aspect)
    {
        static double Share(double h)
        {
            var u = Math.Clamp(2 * h - 1, -1, 1);
            return 0.5 + (u * Math.Sqrt(1 - u * u) + Math.Asin(u)) / Math.PI;
        }
        const int n = 2000;
        double low = -5, high = 5;
        for (var i = 0; i < 50; i++)
        {
            var mid = (low + high) / 2;
            var sum = 0.0;
            for (var k = 0; k < n; k++)
                sum += Share(mid + aspect * grade * ((k + 0.5) / n - 0.5));
            if (sum / n < fill) low = mid; else high = mid;
        }
        return (float)Share((low + high) / 2 + 0.5 * aspect * grade);
    }

    [Theory]
    [InlineData(0.77f, 0.02f, S060)]
    [InlineData(0.77f, -0.04f, S060)]
    [InlineData(0.8f, 0.02f, S282)]
    [InlineData(0.62f, -0.06f, S282)]
    [InlineData(0.95f, 0.05f, S282)]
    [InlineData(0.1f, -0.05f, S282)]
    public void TheSurfaceStaysLevelAndTheWaterTheSame(float fill, float grade, float aspect) =>
        Assert.Equal(Sliced(fill, grade, aspect), BoilerTilt.AtBackhead(fill, grade, aspect), 3);

    [Fact]
    public void HalfFullItMovesByHalfTheLengthTimesTheGrade()
    {
        // At the barrel's widest a height is 4/pi of its share: 2 % under the S282's 8.8 m is 8.8 cm at the backhead.
        var shift = BoilerTilt.AtBackhead(0.5f, 0.02f, S282) - 0.5f;
        Assert.Equal(0.5f * 8.8f * 0.02f, shift * MathF.PI / 4f * 1.7f, 3);
    }

    [Fact]
    public void OnTheLevelAndAtTheEndsNothingMovesNorPastThem()
    {
        Assert.Equal(0.77f, BoilerTilt.AtBackhead(0.77f, 0f, S282));
        Assert.Equal(1f, BoilerTilt.AtBackhead(1f, 0.03f, S282));
        Assert.Equal(0f, BoilerTilt.AtBackhead(0f, 0.03f, S282));
        for (var grade = -0.5f; grade <= 0.5f; grade += 0.01f)
            Assert.InRange(BoilerTilt.AtBackhead(0.9f, grade, S282), 0f, 1f);
        Assert.Equal(0.9f, BoilerTilt.AtBackhead(0.9f, float.NaN, S282));
    }

    [Fact]
    public void ItRisesWithTheFrontUpAndFallsWithItDown()
    {
        var before = 0f;
        for (var grade = -0.08f; grade <= 0.08f; grade += 0.005f)
        {
            var level = BoilerTilt.AtBackhead(0.75f, grade, S060);
            Assert.True(level > before);
            before = level;
        }
    }
}
