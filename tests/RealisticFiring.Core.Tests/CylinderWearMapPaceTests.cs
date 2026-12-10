using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>Valve and cylinder wear set to the map's size (#217).</summary>
    public class CylinderWearMapPaceTests
    {
        [Fact]
        public void StockMapKeepsTheRates()
        {
            Assert.Equal(1f, CylinderBlow.MapPace(16384f));
            Assert.Equal(1f, CylinderBlow.MapPace(8000f));
            Assert.Equal(1f, CylinderBlow.MapPace(float.NaN));
        }

        [Fact]
        public void MurphyBranchWearsAQuarterAsFastPerKilometre()
        {
            var pace = CylinderBlow.MapPace(67584f);
            Assert.InRange(pace, 0.24f, 0.245f);
            var run = new BlowInputs { Distance = 1000f, Lubrication = 1f };
            Assert.Equal(CylinderBlow.Added(run) * pace, CylinderBlow.Added(run, pace), 6);
            // Sylva to Andrews and back (185 km) wears about as much as 45 km does on the stock map.
            var murphy = new CylinderBlow();
            var stock = new CylinderBlow();
            for (var i = 0; i < 185; i++)
                murphy.Step(run, pace);
            for (var i = 0; i < 45; i++)
                stock.Step(run);
            Assert.InRange(murphy.Wear / stock.Wear, 0.98f, 1.02f);
        }

        [Fact]
        public void EveryCauseSlowsAlike()
        {
            var pace = CylinderBlow.MapPace(67584f);
            var harm = new BlowInputs { Distance = 500f, Lubrication = 0.1f, DriftHarm = 0.001f, PrimingHarm = 0.002f };
            Assert.Equal(CylinderBlow.Added(harm) * pace, CylinderBlow.Added(harm, pace), 6);
        }

        [Fact]
        public void AHugeMapStopsAtTheLeastPace()
        {
            Assert.Equal(CylinderBlow.LeastMapPace, CylinderBlow.MapPace(1e7f));
        }
    }
}
