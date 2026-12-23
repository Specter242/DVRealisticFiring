#if !PUBLIC_RELEASE
using System.Collections.Generic;
using System.Reflection;
using DV.HUD;
using DV.Localization;
using DV.Simulation.Cars;
using DV.UI.LocoHUD;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Sim;

namespace RealisticFiring.Patches
{
    // Only replace numeric text. The separate visual callbacks still get normalized values.
    [HarmonyPatch]
    internal static class HudUnits
    {
        private static (bool Readout, bool Speed) lastUnits;

        // The game only sends changed values. Rebind an open HUD once on a unit
        // change so stationary gauges and full tenders also replay their values.
        internal static void RefreshIfChanged()
        {
            var units = (ShownUnits.Readout.Imperial, ImperialLink.Speed.Imperial);
            if (units == lastUnits)
                return;
            lastUnits = units;
            var manager = UnityEngine.Object.FindObjectOfType<HUDManager>();
            if (!manager || !manager.locoHUDVisible)
                return;
            var hud = UnityEngine.Object.FindObjectOfType<HUDInterfacer>();
            if (!hud || !hud.baseControls || !LeftStock.Listed(hud.baseControls.car))
                return;
            hud.FireHUDChangedEvent(false);
            hud.FireHUDChangedEvent(true);
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var name in new[] { "SpeedometerUpdated", "BrakePipeMeterUpdated", "MainResMeterUpdated",
                "BrakeCylMeterUpdated", "SteamMeterUpdated", "ChestPressureMeterUpdated", "FireTemperatureUpdated",
                "TenderCoalLevelUpdated", "TenderWaterLevelUpdated", "SandLevelMeterUpdated", "OilLevelMeterUpdated" })
                yield return AccessTools.DeclaredMethod(typeof(LocoHUDProvider), name, new[] { typeof(float) });
        }

        // Read the original indicator, never a rounded or already converted label.
        [HarmonyAfter(ImperialLink.AssemblyName)]
        private static void Postfix(MethodBase __originalMethod, float value, HUDLocoControls ___locoControls,
            BaseControlsOverrider ___baseControls, bool ___electricsFuseOn)
        {
            var name = __originalMethod.Name;
            var speed = name == "SpeedometerUpdated";
            var units = speed ? ImperialLink.Speed : ShownUnits.Readout;
            var powered = speed || name == "SandLevelMeterUpdated" || name == "OilLevelMeterUpdated";
            if (!units.Imperial || (powered && !___electricsFuseOn) || !___locoControls || !___baseControls
                || !LeftStock.Listed(___baseControls.car))
                return;

            var hud = ___locoControls;
            var meter = name switch
            {
                "SpeedometerUpdated" => hud.basicControls.speedMeter,
                "SandLevelMeterUpdated" => hud.cab.sandMeter,
                "OilLevelMeterUpdated" => hud.cab.oilLevelMeter,
                "BrakePipeMeterUpdated" => hud.braking.brakePipeMeter,
                "MainResMeterUpdated" => hud.braking.mainResMeter,
                "BrakeCylMeterUpdated" => hud.braking.brakeCylMeter,
                "SteamMeterUpdated" => hud.steam.steamMeter,
                "ChestPressureMeterUpdated" => hud.steam.chestPressureMeter,
                "FireTemperatureUpdated" => hud.steam.fireTemp,
                "TenderCoalLevelUpdated" => hud.steam.tenderCoalLevel,
                "TenderWaterLevelUpdated" => hud.steam.tenderWaterLevel,
                _ => null
            };
            if (!meter || !meter.textModule)
                return;

            // The stock oil conversion reuses the coal container, one liter per unit.
            var fuelOil = name == "TenderCoalLevelUpdated" && StockOilConversion.IsOil(___baseControls.car);
            var (number, unit, format) = Reading(name, value, units, fuelOil);
            var text = number.ToString(format, LocalizationAPI.CC);
            // Some steam controls have only a value field.
            if (meter.textModule.textUnit)
            {
                meter.SetTextValue(text);
                meter.SetTextUnit(unit);
            }
            else
                meter.SetTextValue(text + " " + unit);
        }

        internal static (float Number, string Unit, string Format) Reading(string name, float value, DisplayUnits units, bool fuelOil = false) =>
            name switch
            {
                "SpeedometerUpdated" => (value / 1.609344f, "mph", "N0"),
                "FireTemperatureUpdated" => (units.TemperatureValue(value), "°F", "N0"),
                "TenderCoalLevelUpdated" when fuelOil => (units.VolumeValue(value), "gal", "F0"),
                "TenderCoalLevelUpdated" => (units.MassValue(value) / 2000f, "tons", "N1"),
                "SandLevelMeterUpdated" => (units.MassValue(value), "lb", "F0"),
                "OilLevelMeterUpdated" => (units.VolumeValue(value), "gal", "F1"),
                "TenderWaterLevelUpdated" => (units.VolumeValue(value), "gal", "F0"),
                // The HUD receives absolute bar, including one bar of atmosphere.
                _ => (units.PressureValue(value - 1f), "psi", "N0")
            };
    }
}
#endif
