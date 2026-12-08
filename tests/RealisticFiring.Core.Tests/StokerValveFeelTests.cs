using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The stoker valve's drag from shut to full (#191).</summary>
    public class StokerValveFeelTests
    {
        [Fact]
        public void ThreeTurnsTakeAboutThreeTimesTheDrag() =>
            Assert.Equal(330f / 1080f, StokerValveFeel.Sensitivity(), 4);

        [Fact]
        public void ShutToFullTakesThreeTurnsOfDrag()
        {
            // The game's drag: the mouse's travel × 1.8 × the wheel's travel / 90 degrees a unit.
            var perUnit = 1.8f * StokerValveFeel.Travel / 90f * StokerValveFeel.Sensitivity();
            Assert.Equal(StokerValveFeel.Turns * 360f / StokerValveFeel.Travel * (90f / 1.8f), StokerValveFeel.Travel / perUnit, 2);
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
