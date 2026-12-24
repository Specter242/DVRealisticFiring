namespace RealisticFiring.Core.Tests
{
    public class DisplayUnitsTests
    {
        [Theory]
        [InlineData(UnitMode.Auto, false, false)]
        [InlineData(UnitMode.Auto, true, true)]
        [InlineData(UnitMode.Metric, true, false)]
        [InlineData(UnitMode.Metric, false, false)]
        [InlineData(UnitMode.Imperial, true, true)]
        [InlineData(UnitMode.Imperial, false, true)]
        public void OverrideWins(UnitMode mode, bool active, bool expected) =>
            Assert.Equal(expected, new DisplayUnits(mode, active).Imperial);

        [Theory]
        [InlineData(true, "MurphyBranchPoCRailroader", true)]
        [InlineData(true, "MurphyBranchPoC", true)]
        [InlineData(true, "Murphy Branch", true)]
        [InlineData(true, null, false)]
        [InlineData(true, "", false)]
        [InlineData(true, "EuroAlpsRoute", false)]
        [InlineData(false, "MurphyBranchPoCRailroader", false)]
        [InlineData(false, null, false)]
        public void AutoIsImperialOnlyWithMurphyImperialOnMurphyBranch(bool active, string? map, bool expected) =>
            Assert.Equal(expected, new DisplayUnits(UnitMode.Auto, DisplayUnits.AutoImperial(active, map)).Imperial);

        [Fact]
        public void TubeScaleShowsThicknessInTheSelectedUnits()
        {
            var mm = BoilerFouling.ScaleThicknessMm(65.3f, 271.6f);
            Assert.Equal($"{0.096f:F3} mm", new DisplayUnits(UnitMode.Metric).Thickness(mm));
            Assert.Equal($"{0.0038f:F4} in", new DisplayUnits(UnitMode.Imperial).Thickness(mm));
            Assert.Equal(0f, BoilerFouling.ScaleThicknessMm(65.3f, 0f));
        }

        [Fact]
        public void AnExplicitChoiceIgnoresTheMap()
        {
            Assert.True(new DisplayUnits(UnitMode.Imperial, DisplayUnits.AutoImperial(false, null)).Imperial);
            Assert.False(new DisplayUnits(UnitMode.Metric, DisplayUnits.AutoImperial(true, "MurphyBranchPoCRailroader")).Imperial);
        }

        [Fact]
        public void ChecklistSwitchesAllSetpointsAndLiveValuesWithoutChangingDecisions()
        {
            var snapshot = new ChecklistSnapshot { HasStoker = true, BoilerGaugeBar = 2f, StokerMasterBar = 1f };
            foreach (var id in new[] { ChecklistId.StokerSetup, ChecklistId.InjectorsAndWater })
            {
                var metric = FiringChecklists.Evaluate(snapshot, id);
                var imperial = FiringChecklists.Evaluate(snapshot, id, new DisplayUnits(UnitMode.Imperial));
                Assert.Equal(metric.Steps.Select(s => (s.Done, s.Current)), imperial.Steps.Select(s => (s.Done, s.Current)));
                var text = string.Join(" ", imperial.Steps.Select(s => s.Title + " " + s.How));
                Assert.DoesNotContain("bar", text);
                Assert.Contains($"{29f:F1} psi", text);
                if (id == ChecklistId.StokerSetup)
                    Assert.Contains($"{14.5f:F1} psi", text);
            }
        }

        [Fact]
        public void ConvertsPhysicalQuantitiesBeforeRounding()
        {
            var units = new DisplayUnits(UnitMode.Imperial);
            Assert.Equal(14.5037738f, units.PressureValue(1f), 6);
            Assert.Equal(2.204623f, units.MassValue(1f), 5);
            Assert.Equal(1f, units.VolumeValue(3.7854118f), 6);
            Assert.Equal(-40f, units.TemperatureValue(-40f));
            Assert.Equal("212 °F", units.Temperature(100f));
            Assert.Equal("180 °F", units.TemperatureRise(100f));
            Assert.Equal("2 tons", units.TrainMass(1814.36948f));
            Assert.Equal($"{1f:F1} mi", units.Distance(1609.344f));
            Assert.Equal(2f, units.DistanceValue(3218.688f), 5);
            Assert.Equal("mi", units.DistanceUnit);
            Assert.Equal(2f, default(DisplayUnits).DistanceValue(2000f));
            Assert.Equal("km", default(DisplayUnits).DistanceUnit);
            Assert.Equal($"{1f:F1} gal", units.Volume(3.7854118f));
            Assert.Equal($"{14.5f:F1} psi", units.Pressure(1f));
            Assert.Equal($"{2.2f:F1} lb/s", HandPump.Row(HandPumpStop.None, 1f, 2f, units));
            Assert.Equal($"{1f:F1} kg/s", HandPump.Row(HandPumpStop.None, 1f, 2f));
            Assert.Equal("over 29 psi", HandPump.Row(HandPumpStop.Pressure, 0f, 2f, units));
            Assert.Contains("°F", FiringAdvice.Steps(new OilReading(), units).Single(s => s.Title == "Oil warm").How);
            Assert.Contains("°C", FiringAdvice.Steps(new OilReading()).Single(s => s.Title == "Oil warm").How);
        }
    }
}
