using System;
using System.Linq;
using LocoSim.Definitions;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Adapter checks for the par fuel on the firing report (#444): its save,
    /// its way to multiplayer guests, and how the tablet shows it.
    /// </summary>
    internal static class FuelParChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var coalDef = new FireboxDefinition { ID = "firebox", maxCoalCapacity = 150f, burnTime = 120f, efficiencyAtMaxCombustion = 0.5f };
            var box = new RealisticFirebox(coalDef, null);
            box.Run.Mirror(new FiringRunState { Any = true, Distance = 2000, Seconds = 200, Fuel = 333, Water = 2000, Par = 473 });

            var saved = box.GetSaveStateData();
            var loaded = new RealisticFirebox(coalDef, null);
            loaded.SetSaveStateData(JObject.Parse(saved.ToString()));
            check(Math.Abs(loaded.Run.Report.Par - 473.0) < 1e-6 && Math.Abs(loaded.Run.Report.Fuel - 333.0) < 1e-6,
                "a run's par is saved and restored with its fuel");

            var guest = new RealisticFirebox(coalDef, null);
            ClientMirror.Apply(ClientMirror.Capture(box, null, null, null, null), guest, null, null, null, null, "par guest");
            check(Math.Abs(guest.Run.Report.Par - 473.0) < 1e-6, "a run's par reaches multiplayer guests");

            FireOverlay.Row Row(string engine, double fuel, double par, FiringFaults faults = default, float oilPerKg = 1f, double distance = 2000) =>
                TabletRunReport.Of(engine, new FiringRunState { Any = true, Distance = distance, Seconds = 200, Fuel = fuel, Water = 2000, Par = par }, 0.6f, faults, 1f, oilPerKg)
                    .Card.Rows.FirstOrDefault(r => r.Label == "Against par");
            var under = Row("L-022", 333, 473);
            var over = Row("L-022", 518, 473);
            var even = Row("L-022", 333, 333.4);
            var oil = Row("2901", 200, 300, new FiringFaults { Oil = true }, 0.77f);
            check(under.Value == "140 kg under par" && under.Level == AdviceLevel.Ok
                  && over.Value == "45 kg over par" && !over.Level.HasValue
                  && even.Value == "on par"
                  && oil.Value == "77 L under par" && oil.Level == AdviceLevel.Ok,
                $"the firing report compares a run with par ({under.Value}; {over.Value}; {even.Value}; {oil.Value})");
            check(Row("L-022", 33, 47, distance: 200).Label == null && Row("L-022", 333, 0).Label == null,
                "a run too short to judge, or with no par, has no such row");
        }
    }
}
