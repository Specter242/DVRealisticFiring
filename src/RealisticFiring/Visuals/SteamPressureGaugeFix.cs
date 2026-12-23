using DV.Simulation.Ports;
using HarmonyLib;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Corrects cab boiler and steam-chest pressure gauges whose maker set
    /// minValue to 0 bar instead of 1 bar (atmospheric zero) on absolute-bar
    /// ports, so a cold boiler or empty steam chest rests cleanly on 0 instead
    /// of floating ~14.5 psi above zero.
    ///
    /// Audited across all supported steam locomotives (2026-12-15):
    /// - LMS 8F (black &amp; grey): printed Dewrance L.M.S. 0–375 psi dial (red
    ///   line 225 psi). Maker set Pressure Control (boiler.PRESSURE) to 0..28.85
    ///   and Chest Control (steamEngine.STEAM_CHEST_PRESSURE) to 0..25.85.
    /// - LMS Fowler 4F (44422 &amp; 4027): same printed 0–375 psi dial (red line
    ///   175 psi). Maker set Pressure Dial C to 1..26.85 (correct) and Cyl Dial C
    ///   (steamEngine.STEAM_CHEST_PRESSURE) to 0..26.85 (missing 1-bar offset).
    ///
    /// Guarded on minValue ≈ 0 so a future maker update that fixes minValue to 1
    /// is honored untouched.
    /// </summary>
    internal static class SteamPressureGaugeFix
    {
        private const string BoilerPortSuffix = ".PRESSURE";
        private const string ChestPortSuffix = ".STEAM_CHEST_PRESSURE";
        private const float PsiPerBar = 14.5037738f;
        internal const float Lms375PsiAbsMaxBar = 1f + 375f / PsiPerBar;

        internal static bool TryCalibrate(string livery, string portId, float minValue, float maxValue,
            float multiplier, float offset, out float fixedMin, out float fixedMax)
        {
            fixedMin = minValue;
            fixedMax = maxValue;
            if (string.IsNullOrEmpty(livery) || string.IsNullOrEmpty(portId))
                return false;
            if (!Mathf.Approximately(minValue, 0f) || !Mathf.Approximately(multiplier, 1f) || !Mathf.Approximately(offset, 0f))
                return false;

            var isBoiler = portId.EndsWith(BoilerPortSuffix) && !portId.EndsWith(ChestPortSuffix);
            var isChest = portId.EndsWith(ChestPortSuffix);
            if (!isBoiler && !isChest)
                return false;

            if (LocomotiveProfiles.For(livery)?.Cab.PressureGaugeFix is PressureGaugeFixSpec fix
                && ((isBoiler && fix.Boiler) || (isChest && fix.Chest)))
            {
                fixedMin = 1f;
                fixedMax = fix.MaxAbsBar;
                return true;
            }

            return false;
        }

        internal static void Apply(IndicatorPortReader reader)
        {
            if (reader == null || string.IsNullOrEmpty(reader.portId))
                return;
            var car = TrainCar.Resolve(reader.transform);
            if (car == null || car.carLivery == null || LeftStock.IsExcluded(car))
                return;
            var gauge = reader.GetComponent<IndicatorGauge>();
            if (gauge == null)
                return;
            if (!TryCalibrate(car.carLivery.id, reader.portId, gauge.minValue, gauge.maxValue,
                    reader.valueMultiplier, reader.valueOffset, out var fixedMin, out var fixedMax))
                return;
            var oldMin = gauge.minValue;
            var oldMax = gauge.maxValue;
            gauge.minValue = fixedMin;
            gauge.maxValue = fixedMax;
            Main.Mod?.Logger.Log($"{car.carLivery.id}: calibrated '{reader.name}' ({reader.portId}) from {oldMin:F2}..{oldMax:F2} to {fixedMin:F2}..{fixedMax:F2} bar abs (0–375 psi)");
        }
    }

    [HarmonyPatch(typeof(IndicatorPortReader), nameof(IndicatorPortReader.Init))]
    internal static class SteamPressureGaugeFixPatch
    {
        private static void Prefix(IndicatorPortReader __instance) => SteamPressureGaugeFix.Apply(__instance);
    }
}
