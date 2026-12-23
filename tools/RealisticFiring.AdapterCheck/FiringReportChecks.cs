using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The firing report on the game's own boiler: what a tick adds, the
    /// firebox's save and the guest's mirror of it, and the tablet's rows.
    /// </summary>
    internal static class FiringReportChecks
    {
        private const float Dt = 0.05f;

        internal static void Run(Action<bool, string> check)
        {
            var coalDef = new FireboxDefinition { ID = "firebox", maxCoalCapacity = 120f, burnTime = 180f, efficiencyAtMaxCombustion = 0.7f };
            var coal = new RealisticFirebox(coalDef, null);
            CheckTick(check, coal.Run);
            var run = coal.Run.Report;

            var saved = coal.GetSaveStateData();
            var loaded = new RealisticFirebox(coalDef, null);
            loaded.SetSaveStateData(JObject.Parse(saved.ToString()));
            var older = new RealisticFirebox(coalDef, null);
            var without = (JObject)saved.DeepClone();
            without.Remove(EngineRun.SaveKey);
            older.SetSaveStateData(without);
            check(run.Any && Same(loaded.Run.Report, run) && !older.Run.Report.Any && older.GetSaveStateData()[EngineRun.SaveKey] == null,
                "a run is saved with its firebox and goes on after a reload, and a save from before it has none and writes none");

            var begun = new RealisticFirebox(coalDef, null);
            BoilerOf(begun.Run);
            for (var i = 0; i < 400; i++)
                begun.Run.Tick(null, Dt, true, 2f, 0.02f, 0f);
            var begunSave = JObject.Parse(begun.GetSaveStateData().ToString());
            var goesOn = new RealisticFirebox(coalDef, null);
            goesOn.SetSaveStateData(begunSave);
            BoilerOf(goesOn.Run);
            var nothingYet = !goesOn.Run.Report.Any;
            for (var i = 0; i < 200; i++)
                goesOn.Run.Tick(null, Dt, true, 2f, 0.02f, 0f);
            check(nothingYet && Near(goesOn.Run.Report.Distance, 60) && begunSave[EngineRun.SaveKey]["m"] == null,
                $"a run begun and saved before it has gone {FiringRun.CountsFrom:F0} m goes on after a reload ({goesOn.Run.Report.Distance:F0} m)");

            var kept = new EngineRun(oil: false);
            var damaged = new[] { "\"no number\"", "null", "-4", "{}", "\"NaN\"" }.All(value =>
            {
                var bad = (JObject)saved.DeepClone();
                bad[EngineRun.SaveKey]["water"] = JToken.Parse(value);
                kept.Restore(bad);
                return !kept.Report.Any;
            });
            kept.Restore(new JObject { [EngineRun.SaveKey] = "damaged" });
            damaged &= !kept.Report.Any;
            kept.Restore(null);
            var converted = new RealisticOilFirebox(new FireboxDefinition { ID = "firebox", maxCoalCapacity = 200f, burnTime = 100f, efficiencyAtMaxCombustion = 0.6f }, null);
            converted.Run.Restore(saved);
            check(damaged && !converted.Run.Report.Any, "a damaged run is dropped whole, and a coal engine's is not shown on it once it burns oil");

            var guest = new RealisticFirebox(coalDef, null);
            ClientMirror.Apply(ClientMirror.Capture(coal, null, null, null, null), guest, null, null, null, null, "report guest");
            check(Same(guest.Run.Report, run), "a guest's tablet has the host's figures for the run");

            CheckRows(check, run);
            check(Faults.CountAt("the firing report") == 0, "adding up a run reports no fault");
        }

        private static Boiler BoilerOf(EngineRun run)
        {
            var boiler = (Boiler)new BoilerDefinition
            {
                ID = "boiler", diameter = 1.7f, length = 8.8f, spawnPressure = 9f, spawnWaterLevel = 12000f,
                safetyValveOpeningPressure = 15f, safetyValveClosingPressure = 14.8f, maxSafetyValveVentRate = 4f, maxInjectorRate = 5f,
                crownSheetNormalizedWaterLevel = 0.6f, steamOutletNormalizedWaterLevel = 0.98f,
            }.InstantiateImplementation();
            boiler.waterLevelReadOut.Value = 0.8f;
            boiler.safetyValveReadOut.Value = 0.5f;
            boiler.injectorFlowNormalizedReadOut.Value = 0.4f;
            AccessTools.Field(typeof(EngineRun), "boiler").SetValue(run, boiler);
            return boiler;
        }

        private static void CheckTick(Action<bool, string> check, EngineRun run)
        {
            BoilerOf(run);
            for (var i = 0; i < 2000; i++)
                run.Tick(null, Dt, true, 10f, 0.02f, 1f);
            var report = run.Report;
            check(report.Running && Near(report.Distance, 1000) && Near(report.Fuel, 40) && Near(report.ValveSteam, 200) && Near(report.Water, 200)
                  && Near(report.SmokeSeconds, 100) && report.LevelRead && Near(report.LowestLevel, 0.8),
                $"a run adds up the game's own boiler: {report.Distance:F0} m, {report.Fuel:F1} kg of coal, {report.Water:F0} kg of water, {report.ValveSteam:F0} kg lost at the valves");
        }

        private static void CheckRows(Action<bool, string> check, FiringRunState run)
        {
            var all = new FiringFaults { Clinker = true, Ashpan = 1f, Soot = 0.1f, Scale = 0.1f, GlassChoke = 1f, Leaks = 1f };
            var report = TabletRunReport.Of("L-022", run, 0.2f, all);
            var rows = report.Card.Rows;
            string Value(string label) => rows.FirstOrDefault(r => r.Label == label).Value;
            check(report.Empty == null && report.Heading == "Firing report · this run" && rows.Count == 7
                  && Value("Coal burned")?.Contains(" · ") == true && Value("Lowest water") == "20%" && Value("Heavy smoke") == "2 min"
                  && Value("For the next crew") == FiringReport.Left(all) && report.Card.Advice.Level == AdviceLevel.Act,
                "the tablet's firing report has its seven rows and one tip: " + string.Join("; ", rows.Select(r => $"{r.Label}: {r.Value}")));
            var charged = TabletRunReport.Of("L-022", new FiringRunState { Any = true, Distance = 1000, Seconds = 100, Fuel = 100, Water = 500 }, 0.5f,
                new FiringFaults { Oil = true }, 2.5f, 1.5f).Card.Rows;
            string Charged(string label) => charged.First(r => r.Label == label).Value;
            check(Charged("Oil used").StartsWith($"{150:N0} L") && Charged("Water used").StartsWith($"{1250:N0} L"),
                $"water and oil are shown as the tender gave them up: {Charged("Oil used")}; {Charged("Water used")}");
            check(BoilerWaterRig.CooledToward(180f, 400f, 0f, 20f) == 400f && BoilerWaterRig.CooledToward(180f, 400f, 20f, 20f) is var cooler && cooler > 255f && cooler < 265f
                  && BoilerWaterRig.CooledToward(180f, 400f, 28800f, 20f) == 180f && BoilerWaterRig.CooledToward(180f, 90f, 5f, 20f) == 180f,
                "a crown sheet bared as she was left cools over a time skip at its own rate, not at once");
            var none = TabletRunReport.Of("L-022", default, float.NaN, default);
            run.Running = false;
            run.Distance = 200;
            var early = TabletRunReport.Of("L-022", run, float.NaN, new FiringFaults { Oil = true });
            check(none.Empty == TabletRunReport.NoRun && none.Card.Rows.Count == 0 && early.Heading == "Firing report · last run"
                  && !early.Card.Rows.Any(r => (r.Value ?? "").Contains("/")) && early.Card.Rows[1].Label == "Oil used",
                "with no run it says so, and a short one is neither compared nor judged");
        }

        private static bool Near(double value, double expected) => Math.Abs(value - expected) <= 0.002 * expected;

        private static bool Same(FiringRunState a, FiringRunState b) => EqualityComparer<FiringRunState>.Default.Equals(a, b);
    }
}
