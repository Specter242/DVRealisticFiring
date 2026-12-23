using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class GlobeValveTests
    {
        [Fact]
        public void PlugThrottlingHasFineLowEndAndSCurveResponse()
        {
            var v = GlobeValve.PlugThrottling;
            Assert.Equal(0f, v.Flow(0f));
            Assert.Equal(1f, v.Flow(1f));
            // Gentle fine control in the first quarter turn, rising smoothly through mid-travel.
            Assert.InRange(v.Flow(0.10f), 0.03f, 0.07f);
            Assert.InRange(v.Flow(0.25f), 0.12f, 0.18f);
            Assert.InRange(v.Flow(0.50f), 0.38f, 0.50f);
            Assert.InRange(v.Flow(0.75f), 0.72f, 0.82f);
        }

        [Fact]
        public void BevelDiscOpensQuicklyOffSeatAndFlattensNearFull()
        {
            var v = GlobeValve.BevelDisc;
            Assert.Equal(0f, v.Flow(0f));
            Assert.Equal(1f, v.Flow(1f));
            // Quick-opening off seat, saturating toward full open.
            Assert.InRange(v.Flow(0.10f), 0.26f, 0.36f);
            Assert.InRange(v.Flow(0.25f), 0.50f, 0.62f);
            Assert.InRange(v.Flow(0.50f), 0.74f, 0.84f);
            Assert.InRange(v.Flow(0.75f), 0.89f, 0.96f);
            // First quarter of travel delivers more flow than the entire upper half.
            Assert.True(v.Flow(0.25f) > 1f - v.Flow(0.50f));
        }

        [Fact]
        public void BothValvesAreStrictlyMonotonicAndExactlyInvertible()
        {
            foreach (var valve in new[] { GlobeValve.PlugThrottling, GlobeValve.BevelDisc })
            {
                var prev = -1f;
                for (var i = 0; i <= 100; i++)
                {
                    var x = i / 100f;
                    var f = valve.Flow(x);
                    Assert.True(f > prev, $"not strictly increasing at {x}");
                    prev = f;
                    Assert.Equal(x, valve.LiftForFlow(f), 4);
                    Assert.Equal(f, valve.Flow(valve.LiftForFlow(f)), 4);
                }
            }
        }

        [Fact]
        public void HandlesOutOfRangeAndNonFiniteInputsSafely()
        {
            foreach (var valve in new[] { GlobeValve.PlugThrottling, GlobeValve.BevelDisc })
            {
                Assert.Equal(0f, valve.Flow(-1f));
                Assert.Equal(0f, valve.Flow(float.NaN));
                Assert.Equal(1f, valve.Flow(2f));
                Assert.Equal(0f, valve.LiftForFlow(-1f));
                Assert.Equal(0f, valve.LiftForFlow(float.NaN));
                Assert.Equal(1f, valve.LiftForFlow(2f));
            }
        }

        [Fact]
        public void StokerMasterAndThrottleFollowTheirGlobeValveCurves()
        {
            var fire = new FireModel(new FireboxParameters());
            var stoker = new Stoker(new StokerSpec(fire.Parameters, 1f) { MeanCoalBetweenJams = 0f }, fire.Parameters);
            var lowControls = new StokerControls
            {
                Direction = StokerDirection.Forward,
                Throttle = 0.25f,
                MasterJet = 0.25f,
                LeftFront = 0.25f,
                RightFront = 0.25f,
                LeftBack = 0.25f,
                RightBack = 0.25f,
                Fines = 0.25f,
            };
            // Let engine reach steady speed at 25% throttle lift.
            StokerFlow flow = default;
            for (var i = 0; i < 120; i++)
                flow = stoker.Step(0.5f, new StokerInputs { Controls = lowControls, BoilerPressure = 14f, TenderCoal = 1000f, AirFlow = 5f }, fire);

            // Plug-disc throttle at 25% lift runs ~15% speed (well below linear 25%).
            Assert.InRange(stoker.EngineSpeed, 0.12f, 0.18f);
            // Bevel-disc master jet at 25% lift delivers >50% of max manifold pressure (4.1 bar).
            Assert.InRange(flow.ManifoldPressure / stoker.Spec.ManifoldMaxPressure, 0.50f, 0.62f);
            // Plug-disc front jet at 25% lift delivers ~15% of manifold pressure.
            Assert.InRange(flow.LeftFrontPressure / flow.ManifoldPressure, 0.12f, 0.18f);
        }

        private sealed class TestSteam : ISteamProperties
        {
            public float SteamEnthalpy(float pressure) => 2675f + 9f * (pressure - 1f);
            public float WaterEnthalpy(float temperature) => 4.19f * temperature;
            public float WaterTemperature(float enthalpy) => enthalpy / 4.19f;
            public float SaturationTemperature(float pressure) => 100f + 8f * (pressure - 1f);
        }

        [Fact]
        public void SeparateInjectorWaterValveFollowsPlugThrottlingWhileSingleLeverStaysLinear()
        {
            var steam = new TestSteam();
            var spec = new InjectorSpec(maxDelivery: 6f, ratedPressure: 14f) { TechniqueAndHeat = false };

            // Separate two-valve injector: 25% water lift meters ~15% of full delivery, 100% delivers full.
            var twoValve = new Injector(spec);
            InjectorFlow low = default, full = default;
            for (var i = 0; i < 20; i++)
                low = twoValve.Step(0.5f, new InjectorInputs { SteamValve = 1f, WaterValve = 0.25f, BoilerPressure = 14f, TenderWater = 10000f, BoilerSpace = 10000f }, steam);
            for (var i = 0; i < 10; i++)
                full = twoValve.Step(0.5f, new InjectorInputs { SteamValve = 1f, WaterValve = 1f, BoilerPressure = 14f, TenderWater = 10000f, BoilerSpace = 10000f }, steam);

            Assert.Equal(InjectorState.Working, low.State);
            Assert.Equal(InjectorState.Working, full.State);
            // Total nominal jet (WaterIn + Overflow) scales with PlugThrottling.Flow(0.25) (~0.148), well below linear 0.25.
            var lowJet = low.WaterIn + low.Overflow;
            var fullJet = full.WaterIn + full.Overflow;
            Assert.InRange(lowJet / fullJet, 0.12f, 0.18f);

            // Single-lever injector (WaterValve == null) stays linear.
            var singleLever = new Injector(spec);
            InjectorFlow sLow = default, sFull = default;
            for (var i = 0; i < 20; i++)
                sLow = singleLever.Step(0.5f, new InjectorInputs { SteamValve = 0.5f, BoilerPressure = 14f, TenderWater = 10000f, BoilerSpace = 10000f }, steam);
            for (var i = 0; i < 10; i++)
                sFull = singleLever.Step(0.5f, new InjectorInputs { SteamValve = 1f, BoilerPressure = 14f, TenderWater = 10000f, BoilerSpace = 10000f }, steam);
            Assert.Equal(0.5f, (sLow.WaterIn + sLow.Overflow) / (sFull.WaterIn + sFull.Overflow), 2);
        }
    }
}
