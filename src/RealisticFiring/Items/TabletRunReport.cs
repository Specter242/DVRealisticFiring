using System;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Items
{
 internal sealed class TabletRunReport
    {
        internal const string NoRun = "No run to report yet.\nIt starts when you move off with a fire lit.";

        /// <summary>The rows, the engine's name, and the tip.</summary>
        internal FireOverlay.Card Card { get; private set; }

        internal string Heading { get; private set; }

        /// <summary>What to say in place of the rows; null with a run to show.</summary>
        internal string Empty { get; private set; }

        /// <summary>Reads the engine tended from <paramref name="car"/>; null with none.</summary>
        internal static TabletRunReport Read(TrainCar car)
        {
            if (FireboxRegistry.TryGetTended(car, out var coal))
                return Read(coal.Car, coal.Run.Report, CoalFaults(coal));
            return RealisticOilFirebox.TryGetTended(car, out var oil)
                ? Read(oil.Car, oil.Run.Report, new FiringFaults { Oil = true, Soot = oil.Model.FlueSoot }, oil.Feed?.TenderPerFireboxKg ?? 1f)
                : null;
        }

        private static FiringFaults CoalFaults(RealisticFirebox coal) => new FiringFaults
        {
            Clinker = FiringAdvice.WantsCleaning(coal.Model),
            Ashpan = coal.Model.AshpanFill,
        };

        private static TabletRunReport Read(TrainCar engine, FiringRunState run, FiringFaults faults, float oilPerKg = 1f)
        {
            var glass = run.LevelRead ? run.LowestLevel : float.NaN;
            var waterPerKg = 1f;
            if (BoilerWaterRig.TryGet(engine, out var water))
            {
                // By the boiler, which every engine has: with the injectors left stock there is no rig for them.
                if (run.LevelRead)
                    glass = Visuals.GaugeGlass.Read(engine, water.WaterLevelPortId, run.LowestLevel);
                waterPerKg = water.TenderPerKg;
                if (!faults.Oil)
                    faults.Soot = water.Fouling.SootLoss;
                faults.Scale = BoilerFouling.ScaleLossOf(water.Fouling.ScaleMass, water.HeatingSurface);
                faults.GlassChoke = water.ImpuritiesActive && water.HasGlassCocks ? water.GlassChoke.Choke : 0f;
                faults.Leaks = water.ThermalShockActive ? water.ThermalShock.Wear : 0f;
            }
            return Of(engine.ID, run, glass, faults, waterPerKg, oilPerKg);
        }

        /// <summary>
        /// Lays a run out as the tablet shows it; <paramref name="glass"/> is its lowest water on the cab's glass scale, NaN
        /// unread. Water and oil are shown as the tender gave them up, <paramref name="waterPerKg"/> and
        /// <paramref name="oilPerKg"/> of its liters for each kg of the run's: the game charges it several times over on some engines.
        /// </summary>
        internal static TabletRunReport Of(string engine, FiringRunState run, float glass, FiringFaults faults, float waterPerKg = 1f, float oilPerKg = 1f)
        {
            var card = new FireOverlay.Card { Loco = engine, Oil = faults.Oil };
            var report = new TabletRunReport { Card = card };
            if (!run.Any)
            {
                report.Heading = "Firing report";
                report.Empty = NoRun;
                card.Advice = new Advice(AdviceLevel.Ok, "It adds up fuel, water, and smoke, and ends when the engine has stood for 5 minutes.");
                return report;
            }
            report.Heading = run.Running ? "Firing report · this run" : "Firing report · last run";
            var judged = FiringReport.Judged(run);
            AdviceLevel? Marked(double score) => !judged ? (AdviceLevel?)null : score > 0.0 ? AdviceLevel.Watch : AdviceLevel.Ok;
            void Add(string label, string value, AdviceLevel? level = null) =>
                card.Rows.Add(new FireOverlay.Row { Label = label, Value = value, Level = level });

            Add("Distance", $"{Lengths.Distance((float)run.Distance)} in {Minutes(run.Seconds)}");
            if (faults.Oil)
                Add("Oil used", Liquid(run.Fuel * oilPerKg) + PerDistance(run.Fuel * oilPerKg, run, Liquid));
            else
                Add("Coal burned", Amount(run.Fuel) + PerDistance(run.Fuel, run, Amount));
            if (judged && run.Par > 0.0)
            {
                var shownSaved = (run.Par - run.Fuel) * (faults.Oil ? oilPerKg : 1f);
                var shownUnit = faults.Oil ? (Func<double, string>)Liquid : Amount;
                if (shownSaved >= 0.5)
                    Add("Against par", $"{shownUnit(shownSaved)} under par", AdviceLevel.Ok);
                else if (shownSaved <= -0.5)
                    Add("Against par", $"{shownUnit(-shownSaved)} over par");
                else
                    Add("Against par", "on par", AdviceLevel.Ok);
            }
            Add("Water used", Liquid(run.Water * waterPerKg) + PerDistance(run.Water * waterPerKg, run, Liquid));
            Add("Safety valves", $"{Amount(run.ValveSteam)} of steam lost", Marked(FiringReport.ValveScore(run)));
            Add("Heavy smoke", Minutes(run.SmokeSeconds), Marked(FiringReport.SmokeScore(run)));
            Add("Lowest water", float.IsNaN(glass) ? "not read" : $"{Math.Round(glass * 100f):F0}%",
                float.IsNaN(glass) ? (AdviceLevel?)null : glass < FiringAdvice.LowGlass ? AdviceLevel.Act : AdviceLevel.Ok);
            var left = FiringReport.Left(faults);
            Add("For the next crew", left ?? "nothing to put right", left != null ? AdviceLevel.Watch : AdviceLevel.Ok);
            card.Advice = FiringReport.Say(FiringReport.Tip(run, glass, faults), glass, faults.Oil);
            return report;
        }

        private static string Amount(double kg) => Readout.Mass((float)kg, "N0");

        private static string Liquid(double liters) => Readout.Volume((float)liters, "N0");

        // Compared from the distance a run is judged at: over a few meters it says nothing.
        private static string PerDistance(double amount, FiringRunState run, Func<double, string> shown) =>
            FiringReport.Judged(run)
                ? $" · {shown(amount / Lengths.DistanceValue((float)run.Distance))}/{Lengths.DistanceUnit}"
                : "";

        private static string Minutes(double seconds)
        {
            var minutes = (long)Math.Round(seconds / 60.0);
            return minutes == 0 && seconds > 0.0 ? "under 1 min" : minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
        }
    }
}
