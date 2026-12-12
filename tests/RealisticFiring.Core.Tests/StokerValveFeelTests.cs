using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The stoker valve's drag from shut to full (#191).</summary>
    public class StokerValveFeelTests
    {
        [Fact]
        public void FullTwoTurnWheelUsesNaturalUnscaledSensitivity() =>
            Assert.Equal(1f, StokerValveFeel.Sensitivity(), 4);

        [Fact]
        public void ShorterTravelScalesToMatchMultiTurnDrag()
        {
            Assert.Equal(330f / 1080f, StokerValveFeel.Sensitivity(3f, 330f), 4);
            var perUnit = 1.8f * 330f / 90f * StokerValveFeel.Sensitivity(3f, 330f);
            Assert.Equal(3f * 360f / 330f * (90f / 1.8f), 330f / perUnit, 2);
        }

        [Fact]
        public void NeverFasterThanTheGameNorStuck()
        {
            Assert.Equal(1f, StokerValveFeel.Sensitivity(0.5f));
            Assert.Equal(0.05f, StokerValveFeel.Sensitivity(100f));
            Assert.Equal(1f, StokerValveFeel.Sensitivity(float.NaN));
            Assert.Equal(1f, StokerValveFeel.Sensitivity(0f));
        }
    }
}
