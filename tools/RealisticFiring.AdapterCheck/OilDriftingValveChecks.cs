using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.Serialization;
using DV.Simulation.Cars;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Patches;
using RealisticFiring.Sim;
using RealisticFiring.Upgrades;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    internal static class OilDriftingValveChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var settings = Main.Settings;
            var session = AccessTools.Field(typeof(Main), "session");
            var previous = session.GetValue(null);
            var career = Fittings.InCareerOverride;
            try
            {
                Main.Settings = new Settings
                {
                    UpgradeScope = UpgradeScope.PerLocomotive,
                    S060OilBurner = UpgradeRule.BuyInCareer,
                    S282OilBurner = UpgradeRule.BuyInCareer,
                    DriftingValve = UpgradeRule.BuyInCareer,
                };
                session.SetValue(null, Session.From(Main.Settings));
                Fittings.InCareerOverride = true;
                foreach (var livery in new[] { StockOilConversion.TankLivery, StockOilConversion.Livery })
                    CheckConversion(livery, check);
                check(!OilControlsPatch.SavedValves("unlisted").Contains(DriftingFittings.ValveControl),
                    "the oil burner adds no drifting control to a livery without a drifting valve");
            }
            finally
            {
                Fittings.ClearLocalForTests();
                Fittings.InCareerOverride = career;
                Main.Settings = settings;
                session.SetValue(null, previous);
            }
        }

        private static void CheckConversion(string livery, Action<bool, string> check)
        {
            var guid = PerLocoUpgradesChecks.OilGuid;
            void Fit(UpgradeMask mask) => Fittings.LoadLocalForTests(UpgradeMask.None,
                new[] { new KeyValuePair<string, UpgradeMask>(guid, StockOilConversion.Flag(livery) | mask) });
            Fit(UpgradeMask.None);
            var car = PerLocoUpgradesChecks.Spawn(guid, guest: false, livery: livery).Car;
            try
            {
                _ = new RealisticOilFirebox(new FireboxDefinition { ID = "firebox" }, car);
                var valves = OilControlsPatch.SavedValves(livery).ToArray();
                check(OilBurnerFit.IsOilBurner(car) && !FireboxRegistry.IsSupported(car)
                    && DriftingValveCab.Valve.CanTrack(car) && !JetsCab.Valve.CanTrack(car)
                    && valves.Count(v => v.PortId == "rfDriftingValve.EXT_IN" && v.Default == 0f) == 1,
                    $"{livery} on oil reserves the drifting valve and tracks the cab before purchase, without coal jets");

                // Simulate a saved opening on the engine's actual control port. Only a
                // fitted valve can admit steam, even if its port already has a value.
                var ports = valves.Select(v => new Port(v.Id,
                    new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0.6f));
                var flow = (SimulationFlow)FormatterServices.GetUninitializedObject(typeof(SimulationFlow));
                AccessTools.Field(typeof(SimulationFlow), "fullPortIdToPort").SetValue(flow,
                    new ReadOnlyDictionary<string, Port>(ports.ToDictionary(p => p.id)));
                var sim = (SimController)FormatterServices.GetUninitializedObject(typeof(SimController));
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(sim, new IntPtr(1));
                AccessTools.Field(typeof(SimController), "simFlow").SetValue(sim, flow);
                AccessTools.Field(typeof(TrainCar), "_simController").SetValue(car, (sim, true));
                var engine = (ReciprocatingSteamEngine)FormatterServices.GetUninitializedObject(typeof(ReciprocatingSteamEngine));
                EngineDrift.Register(car, engine);
                var before = EngineDrift.ValveOpening(car, engine);
                Fit(UpgradeMask.DriftingValve);
                check(before == 0f && EngineDrift.ValveOpening(car, engine) == 0.6f,
                    $"{livery} on oil reads the drifting valve opening only after purchase, without rebuilding the graph");
            }
            finally
            {
                ((Dictionary<TrainCar, RealisticOilFirebox>)AccessTools.Field(typeof(RealisticOilFirebox), "ByCar").GetValue(null)).Remove(car);
            }
        }
    }
}
