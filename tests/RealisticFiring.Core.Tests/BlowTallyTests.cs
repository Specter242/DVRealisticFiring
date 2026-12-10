using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The rings' and valves' wear by its cause, for the log (#230).</summary>
    public class BlowTallyTests
    {
        [Fact]
        public void TheCausesAddUpToTheWear()
        {
            var blow = new CylinderBlow();
            var steps = new[]
            {
                new BlowInputs { Distance = 500f, Lubrication = 1f },
                new BlowInputs { Distance = 500f, Lubrication = 0.2f },
                new BlowInputs { Distance = 100f, Lubrication = 0.9f, DriftHarm = 0.001f },
                new BlowInputs { Distance = 50f, Lubrication = 0.8f, PrimingHarm = 0.004f },
            };
            foreach (var s in steps)
                blow.Step(s, 0.24f);
            Assert.Equal(blow.Wear, blow.Tally.Total, 6);
            Assert.True(blow.Tally.Dry > blow.Tally.Running);
            Assert.Equal(0.24f * 2f * 0.001f, blow.Tally.Drift, 6);
            Assert.Equal(0.24f * CylinderBlow.PrimingShare * 0.004f, blow.Tally.Priming, 6);
            Assert.Equal(1.15f, blow.Tally.Kilometres, 4);
            Assert.Equal(0.2f, blow.Tally.LowestLubrication, 4);
            Assert.Contains("short of oil", blow.Tally.Line());
        }

        [Fact]
        public void StandingStillLeavesTheLowestOilAlone()
        {
            var blow = new CylinderBlow();
            blow.Step(new BlowInputs { Distance = 0f, Lubrication = 0f });
            Assert.Equal(1f, blow.Tally.LowestLubrication);
            Assert.Equal(0f, blow.Tally.Total);
        }
    }
}
