using System;
using System.Collections.Generic;
using RealisticFiring.Core;
using Xunit;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests
{
    public sealed class FuelParTests
    {
        private const double Dt = 0.05;
        private readonly ITestOutputHelper output;

        public FuelParTests(ITestOutputHelper output) => this.output = output;

        [Fact]
        public void Every_supported_engine_family_has_sensible_par_and_fallback_scales_with_size()
        {
            var families = new[]
            {
                "LocoS282A", "LocoS060", "Jk3A",
                "em_fowler_4f_44422", "em_fowler_4f_4027",
                "em_lms_8f_loc_black", "em_lms_8f_loc_grey",
                "S2102-720", "S2102-870A",
                "S464-730", "FEF-3", "S484-840A", "A.T.&S.F. 2901-A",
                "S260N-580A", "S040N-270", "S0440NG-890", "S440NCF-400A",
            };
            foreach (var id in families)
            {
                var p = FuelPar.ForLivery(id);
                Assert.True(p.Valid, id);
                Assert.InRange(p.StandingKgPerSecond, 0.005, 0.065);
                Assert.InRange(p.SelfKgPerKm, 3.0, 20.0);
                Assert.InRange(p.LoadKgPerGrossTonKm, 0.025, 0.065);
            }

            // Larger superheated engines burn less per gross ton-km of cargo than lower-superheat
            // road engines, but more to move their own heavy mass and stand.
            Assert.True(FuelPar.HeavySuperheated.LoadKgPerGrossTonKm < FuelPar.S282.LoadKgPerGrossTonKm);
            Assert.True(FuelPar.S282.LoadKgPerGrossTonKm < FuelPar.MediumBritishFreight.LoadKgPerGrossTonKm);
            Assert.True(FuelPar.HeavySuperheated.SelfKgPerKm > FuelPar.S282.SelfKgPerKm);
            Assert.True(FuelPar.S282.SelfKgPerKm > FuelPar.Switcher.SelfKgPerKm);
            Assert.True(FuelPar.Switcher.SelfKgPerKm > FuelPar.NarrowGauge.SelfKgPerKm);

            // Unlisted fallback adapts smoothly to locomotive mass and max combustion rate.
            var small = FuelPar.ForLivery("CustomSmall", 40f, 0.3f);
            var big = FuelPar.ForLivery("CustomBig", 280f, 1.8f);
            var unknown = FuelPar.ForLivery("CustomUnknown");
            Assert.True(small.Valid && big.Valid && unknown.Valid);
            Assert.True(big.SelfKgPerKm > small.SelfKgPerKm);
            Assert.True(big.StandingKgPerSecond > small.StandingKgPerSecond);
        }

        [Fact]
        public void Model_check_S282_mixed_grade_run_through_fire_cylinders_and_auto_fireman()
        {
            // Run the stock S282 (162 t loco+tender, 600 t freight, 10 km mixed-grade route, 180 s standing)
            // through the real FireModel, SteamCylinders, Superheater (Type A), RoadReckoner, and AutoFireman.
            var spec = EngineSimSpec.S282;
            var standing600 = MeasureStanding(spec, 600f);
            var light = SimulateMixedGradeRun(spec, trailingTonnes: 0f, RunStyle.Average);
            var avg300 = SimulateMixedGradeRun(spec, trailingTonnes: 300f, RunStyle.Average);
            var good = SimulateMixedGradeRun(spec, trailingTonnes: 600f, RunStyle.WellFired);
            var average = SimulateMixedGradeRun(spec, trailingTonnes: 600f, RunStyle.Average);
            var wasteful = SimulateMixedGradeRun(spec, trailingTonnes: 600f, RunStyle.Wasteful);

            var par = FuelPar.Par(FuelPar.S282, standingSeconds: 180.0, selfDistanceMeters: 10000.0, grossTonKm: 6000.0);
            output.WriteLine($"S282 standing 600s: {standing600:F2} kg ({standing600 / 600.0:F4} kg/s)");
            output.WriteLine($"S282 light 10km (180s stand): {light:F1} kg (moving ~{(light - standing600 * 180.0 / 600.0) / 10.0:F2} kg/km)");
            output.WriteLine($"S282 300t 10km avg={avg300:F1} kg -> (avg300-light)/3000={(avg300 - light) / 3000.0:F4} kg/gtkm");
            output.WriteLine($"S282 600t 10km: well={good:F1} kg, avg={average:F1} kg, wasteful={wasteful:F1} kg, par={par:F1} kg");
            output.WriteLine($"S282 implied load rate (avg-light)/6000: {(average - light) / 6000.0:F4} kg/gtkm");
            output.WriteLine($"S282 ratios to par: well={good / par:P1}, avg={average / par:P1}, wasteful={wasteful / par:P1}");

            // Well-fired beats par by 5-20%; average lands about on par; wasteful is clearly over par.
            Assert.InRange(good / par, 0.80, 0.95);
            Assert.InRange(average / par, 0.93, 1.07);
            Assert.True(wasteful > par * 1.05, $"wasteful S282 burned {wasteful:F1} kg vs par {par:F1} kg");
        }

        [Fact]
        public void Model_check_S060_mixed_grade_run_through_fire_cylinders_and_auto_fireman()
        {
            // Run the stock S060 (46 t tank engine, 250 t freight, 4 km mixed-grade route, 120 s standing)
            // through the real FireModel, saturated stock-admission cylinders, RoadReckoner, and AutoFireman.
            var spec = EngineSimSpec.S060;
            var standing600 = MeasureStanding(spec, 600f);
            var light = SimulateMixedGradeRun(spec, trailingTonnes: 0f, RunStyle.Average);
            var good = SimulateMixedGradeRun(spec, trailingTonnes: 250f, RunStyle.WellFired);
            var average = SimulateMixedGradeRun(spec, trailingTonnes: 250f, RunStyle.Average);
            var wasteful = SimulateMixedGradeRun(spec, trailingTonnes: 250f, RunStyle.Wasteful);

            var par = FuelPar.Par(FuelPar.Switcher, standingSeconds: 120.0, selfDistanceMeters: 4000.0, grossTonKm: 1000.0);
            output.WriteLine($"S060 standing 600s: {standing600:F2} kg ({standing600 / 600.0:F4} kg/s)");
            output.WriteLine($"S060 light 4km (120s stand): {light:F1} kg (moving ~{(light - standing600 * 120.0 / 600.0) / 4.0:F2} kg/km)");
            output.WriteLine($"S060 250t 4km: well={good:F1} kg, avg={average:F1} kg, wasteful={wasteful:F1} kg, par={par:F1} kg");
            output.WriteLine($"S060 implied load rate (avg-light)/1000: {(average - light) / 1000.0:F4} kg/gtkm");
            output.WriteLine($"S060 ratios to par: well={good / par:P1}, avg={average / par:P1}, wasteful={wasteful / par:P1}");

            // Well-fired beats par cleanly; average lands about on par; wasteful is clearly over par.
            Assert.InRange(good / par, 0.65, 0.95);
            Assert.InRange(average / par, 0.93, 1.07);
            Assert.True(wasteful > par * 1.10, $"wasteful S060 burned {wasteful:F1} kg vs par {par:F1} kg");
        }

        [Fact]
        public void Model_check_oil_burner_beats_par_when_well_fired_and_exceeds_par_when_wasteful()
        {
            // Verify HeavySuperheated par against OilFire (Santa Fe 2901 sized to 26.86 MW: 200 kg / 137 s, 0.6 eff)
            // on a 10 km, 800 t haul (1,140 t gross with 340 t loco+tender) at 14 m/s (~50 km/h).
            var oilBox = new FireboxParameters(200f, 137f, 0.6f, 0f);
            var goodBurned = SimulateOilHaul(oilBox, excessAir: 1.25f, atomizerRatio: 1.1f, doorOpening: 0f, steamEfficiencyMjPerKg: 0.34f);
            var sloppyBurned = SimulateOilHaul(oilBox, excessAir: 3.0f, atomizerRatio: 4.5f, doorOpening: 0.3f, steamEfficiencyMjPerKg: 0.22f);

            var par = FuelPar.Par(FuelPar.HeavySuperheated, standingSeconds: 180.0, selfDistanceMeters: 10000.0, grossTonKm: 8000.0);
            output.WriteLine($"Oil 2901 800t 10km: well={goodBurned:F1} kg, wasteful={sloppyBurned:F1} kg, par={par:F1} kg");
            Assert.True(goodBurned < par * 0.90, $"well-fired oil 2901 burned {goodBurned:F1} kg vs par {par:F1} kg");
            Assert.True(sloppyBurned > par, $"wasteful oil 2901 burned {sloppyBurned:F1} kg vs par {par:F1} kg");
        }

        [Fact]
        public void A_run_adds_up_its_par_and_a_new_run_starts_from_none()
        {
            var run = new FiringRun();
            for (var i = 0; i < 2000; i++)
                run.Step(Dt, new FiringRunInputs { FireOn = true, Speed = 10f, Fuel = 0.012f, Par = 0.020f, WaterLevel = 0.6f });
            Assert.InRange(run.Report.Par, 39.0, 40.1);

            // After standing 5 min to end the run, a new one of 60 m has only its own.
            run.StandThroughSkip(FiringRun.StandingEnds + 10.0);
            Assert.False(run.Report.Running);
            Assert.True(run.Report.Par > 39.0);
            for (var i = 0; i < 120; i++)
                run.Step(Dt, new FiringRunInputs { FireOn = true, Speed = 10f, Fuel = 0.01f, Par = 0.015f, WaterLevel = 0.6f });
            Assert.True(run.Report.Running);
            Assert.InRange(run.Report.Par, 1.7, 1.81);
        }

        [Fact]
        public void Par_takes_nothing_from_a_reading_that_is_no_number()
        {
            Assert.Equal(0.0, FuelPar.Par(FuelPar.S282, double.NaN, double.PositiveInfinity, -1.0));
            Assert.Equal(0.0, FuelPar.Par(default, 60.0, 1000.0, 100.0));
        }

        private enum RunStyle { WellFired, Average, Wasteful }

        private sealed class EngineSimSpec
        {
            public FootplateEngine Engine = null!;
            public float InjectorDelivery;
            public float LocoTonnes;
            public float Bore, Stroke, CylVolL, ChestVolL, WheelDia;
            public bool TakesStockSteam;
            public SuperheaterSpec Superheater = null!;
            public float AirPumpSteam;
            public float StandingSeconds;
            public (float Meters, float Grade, float Speed)[] Legs = null!;

            public static readonly EngineSimSpec S282 = new EngineSimSpec
            {
                Engine = FootplateEngine.S282Like,
                InjectorDelivery = 4f,
                LocoTonnes = 162f,
                Bore = 0.61f,
                Stroke = 0.711f,
                CylVolL = 207.8f,
                ChestVolL = 1000f,
                WheelDia = 1.42f,
                TakesStockSteam = false,
                Superheater = new SuperheaterSpec { Kind = "Type A", FullSuperheat = 136f, HalfSuperheat = 136f * 0.72f, StandingSuperheat = 400f, TimeConstant = 75f },
                AirPumpSteam = 0.06f,
                StandingSeconds = 180f,
                Legs = new[]
                {
                    (2000f, 0.000f, 12.5f),
                    (2500f, 0.012f, 9.0f),
                    (1500f, 0.005f, 11.0f),
                    (2000f, -0.010f, 12.5f),
                    (2000f, 0.000f, 12.5f),
                },
            };

            public static readonly EngineSimSpec S060 = new EngineSimSpec
            {
                Engine = FootplateEngine.S060,
                InjectorDelivery = 2.7f,
                LocoTonnes = 46f,
                Bore = 0.419f,
                Stroke = 0.610f,
                CylVolL = 84.1f,
                ChestVolL = 200f,
                WheelDia = 1.22f,
                TakesStockSteam = true,
                Superheater = SuperheaterSpec.None,
                AirPumpSteam = 0.04f,
                StandingSeconds = 120f,
                Legs = new[]
                {
                    (800f, 0.000f, 8.5f),
                    (1000f, 0.012f, 6.0f),
                    (600f, 0.005f, 7.5f),
                    (800f, -0.010f, 8.5f),
                    (800f, 0.000f, 8.5f),
                },
            };
        }

        private static float SteamVolume(float pressure) => 1720f * MathF.Pow(Math.Max(1f, pressure), -0.951f);
        private static float SteamPressure(float volume) => MathF.Pow(Math.Max(1f, volume) / 1720f, -1.0515248f);

        private static double MeasureStanding(EngineSimSpec spec, float seconds)
        {
            var targetP = AutoFireman.PressureFor(FiremanMode.Road, spec.Engine.SafetyValve);
            var fp = new Footplate(FiremanMode.Road, coal: 0.2f * spec.Engine.Firebox.MaxCoalCapacity, pressure: targetP,
                injectorDelivery: spec.InjectorDelivery, engine: spec.Engine);
            fp.Standing = true;
            fp.AirPumpSteam = spec.AirPumpSteam;
            // Warm up 120 s so fire and pressure settle, then measure the next `seconds`.
            fp.Run(120f);
            var before = fp.CoalBurned;
            fp.Run(seconds);
            return fp.CoalBurned - before;
        }

        private static double SimulateMixedGradeRun(EngineSimSpec spec, float trailingTonnes, RunStyle style)
        {
            var targetP = AutoFireman.PressureFor(FiremanMode.Road, spec.Engine.SafetyValve);
            var fp = new Footplate(FiremanMode.Road, coal: 0.25f * spec.Engine.Firebox.MaxCoalCapacity, pressure: targetP,
                injectorDelivery: spec.InjectorDelivery, engine: spec.Engine);
            fp.AirPumpSteam = spec.AirPumpSteam;
            var cyl = new SteamCylinders(new CylinderSpec(), spec.Bore, spec.Stroke, spec.Engine.FullWorkSteam);
            cyl.WallCondensation = !spec.TakesStockSteam;
            var sh = new Superheater(spec.Superheater);
            var totalMassKg = (spec.LocoTonnes + trailingTonnes) * 1000f;
            var wheelCirc = MathF.PI * spec.WheelDia;
            var cylVolM3 = spec.CylVolL * 0.001f;
            const float mechEff = 0.90f;

            // Settle 60 s standing before the measured trip begins.
            fp.Standing = true;
            fp.Run(60f);
            var startBurn = fp.CoalBurned;
            var startCoal = fp.Fire.CoalMass;

            // Standing part of the trip.
            fp.Standing = true;
            fp.EngineSteam = 0f;
            fp.Run(spec.StandingSeconds);

            var lastSteam = 0f;
            for (var i = 0; i < spec.Legs.Length; i++)
            {
                var (meters, grade, speed) = spec.Legs[i];
                var legSeconds = meters / speed;
                fp.Standing = false;
                // Look ahead to the next leg for the competent fireman (simulates reading grades).
                if (style != RunStyle.Wasteful && i + 1 < spec.Legs.Length && spec.Legs[i + 1].Grade > grade)
                    fp.SteamAhead = Math.Min(fp.FullWork, RoadReckoner.Pull(totalMassKg, spec.Legs[i + 1].Speed, spec.Legs[i + 1].Grade) / 3.0e5f);
                else
                    fp.SteamAhead = null;

                var turns = speed / wheelCirc;
                var strokesPerSec = 4f * turns;

                for (var t = 0f; t < legSeconds - 1e-4f; t += Footplate.Dt)
                {
                    var pullW = RoadReckoner.Pull(totalMassKg, speed, grade);
                    var steamKgS = 0f;
                    if (pullW > 1000f)
                    {
                        var boilerP = Math.Max(4f, fp.Pressure);
                        var satT = SteamCylinders.SaturationTemperature(boilerP);
                        var intakeT = satT + sh.Superheat;

                        (float Power, float Steam) Eval(float cutoff, float chestP)
                        {
                            cyl.Set(cutoff, lastSteam, chestP, intakeT);
                            var chestSteam = spec.ChestVolL / SteamVolume(chestP);
                            var admit = cyl.Admit(chestP, chestSteam, spec.ChestVolL, spec.CylVolL, turns, SteamVolume, SteamPressure);
                            var mass = spec.TakesStockSteam
                                ? SteamCylinders.StockAdmission(cutoff, chestSteam, spec.ChestVolL, spec.CylVolL)
                                : admit.Mass;
                            var cycleMep = cyl.Cycle(admit.Pressure).MeanEffectivePressure;
                            return (Math.Max(0f, strokesPerSec * cycleMep * 1e5f * cylVolM3 * mechEff), strokesPerSec * mass);
                        }

                        var maxChest = boilerP * 0.92f;
                        if (style == RunStyle.WellFired)
                        {
                            // Economical engineer: wide throttle, shortest practical cutoff (20% on superheated,
                            // 25% on saturated stock-admission shunter) that holds speed.
                            var lo = spec.TakesStockSteam ? 0.28f : 0.18f;
                            var hi = 0.78f;
                            if (Eval(lo, maxChest).Power >= pullW)
                            {
                                var pLo = 1.2f;
                                var pHi = maxChest;
                                for (var k = 0; k < 10; k++)
                                {
                                    var mid = 0.5f * (pLo + pHi);
                                    if (Eval(lo, mid).Power < pullW) pLo = mid; else pHi = mid;
                                }
                                steamKgS = Eval(lo, pHi).Steam;
                            }
                            else
                            {
                                for (var k = 0; k < 10; k++)
                                {
                                    var mid = 0.5f * (lo + hi);
                                    if (Eval(mid, maxChest).Power < pullW) lo = mid; else hi = mid;
                                }
                                steamKgS = Eval(hi, maxChest).Steam;
                            }
                        }
                        else
                        {
                            // Average player runs ~42% cutoff and modulates throttle; wasteful player runs ~65% cutoff wire-drawn.
                            var cutoff = style == RunStyle.Wasteful ? 0.65f : 0.42f;
                            if (Eval(cutoff, maxChest).Power < pullW)
                            {
                                var lo = cutoff;
                                var hi = 0.82f;
                                for (var k = 0; k < 8; k++)
                                {
                                    var mid = 0.5f * (lo + hi);
                                    if (Eval(mid, maxChest).Power < pullW) lo = mid; else hi = mid;
                                }
                                steamKgS = Eval(hi, maxChest).Steam;
                            }
                            else
                            {
                                var pLo = 1.2f;
                                var pHi = maxChest;
                                for (var k = 0; k < 10; k++)
                                {
                                    var mid = 0.5f * (pLo + pHi);
                                    if (Eval(cutoff, mid).Power < pullW) pLo = mid; else pHi = mid;
                                }
                                steamKgS = Eval(cutoff, pHi).Steam;
                            }
                        }
                        steamKgS = Math.Min(spec.Engine.FullWorkSteam, steamKgS);
                    }

                    lastSteam = steamKgS;
                    fp.EngineSteam = steamKgS;
                    if (style == RunStyle.Wasteful)
                    {
                        // Wasteful firing: leaves door cracked 35% and rides heavy blower/popping valves.
                        fp.Fireman.Mode = FiremanMode.Off;
                        fp.Door = 0.35f;
                        fp.Damper = 1f;
                        fp.Blower = pullW <= 1000f ? 0.55f : 0.15f;
                        var targetCoal = Math.Min(spec.Engine.Firebox.MaxCoalCapacity * 0.85f,
                            Math.Max(0.45f * spec.Engine.Firebox.MaxCoalCapacity, steamKgS * 12f));
                        if (fp.Fire.CoalMass < targetCoal)
                            fp.Fire.AddCoalEvenly(Math.Min(4f, targetCoal - fp.Fire.CoalMass));
                        fp.InjectorLever = fp.Glass < 0.6f ? 0.6f : 0f;
                    }

                    var fireShare = fp.Fire.Heat / Math.Max(1f, fp.Fire.Parameters.MaxHeatOutput);
                    sh.Step(fireShare, steamKgS / Math.Max(0.1f, fp.FullWork), 1f, Footplate.Dt);
                    fp.Run(Footplate.Dt);
                }
            }
            return fp.CoalBurned - startBurn;
        }

        private static double SimulateOilHaul(FireboxParameters box, float excessAir, float atomizerRatio, float doorOpening, float steamEfficiencyMjPerKg)
        {
            var oil = new OilFire(box);
            oil.PrepareFire();
            const float totalMassKg = 1_140_000f;
            const float speed = 14f;
            const float stepDt = 0.5f;
            var burned = 0.0;

            void RunPhase(float seconds, float grade, float auxSteam)
            {
                var pullW = grade >= 0f ? RoadReckoner.Pull(totalMassKg, speed, grade) : 0f;
                // Feedwater heater saves ~10% boiler heat on the 2901.
                var steamKgS = pullW / (steamEfficiencyMjPerKg * 1e6f) + auxSteam;
                var heatNeedW = steamKgS * AutoFiremanBase.SteamHeat * 0.90f;
                var targetRate = Math.Min(oil.MaxFeed, box.Efficiency.RateFor(heatNeedW) * (1f + 0.35f * doorOpening + 0.12f * Math.Max(0f, excessAir - 1.4f)));
                var valve = Math.Min(1f, Math.Max(0.03f, targetRate / oil.MaxFeed));
                var atom = Math.Min(1f, Math.Max(0.05f, valve * atomizerRatio / OilFire.AtomizerCapacity));
                for (var t = 0f; t < seconds; t += stepDt)
                {
                    burned += oil.Step(stepDt, new OilFireInputs
                    {
                        FiringValve = valve,
                        Atomizer = atom,
                        Heater = 0.05f,
                        AirFlow = Math.Max(0.4f, targetRate * FireModel.StoichiometricAirPerCoal * excessAir),
                        DoorOpening = doorOpening,
                        Exhaust = grade > 0f ? 0.65f : 0.15f,
                        BoilerPressure = 21f,
                        BoilerTemperature = 215f,
                        TenderFuel = 20000f,
                    });
                }
            }

            // 180 s standing + 10,000 m at 14 m/s = 714 s (35% climb 1.4%, 35% level, 30% coasting)
            RunPhase(180f, -1f, 0.18f);
            RunPhase(250f, 0.014f, 0.20f);
            RunPhase(250f, 0.000f, 0.20f);
            RunPhase(214f, -1f, 0.12f);
            return burned;
        }
    }
}
