using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    internal static class ImperialChecks
    {
        internal static void CheckHudReadings(Action<bool, string> check)
        {
            var units = new DisplayUnits(UnitMode.Imperial);
            void Expect(string callback, float raw, float expected, string label)
            {
                var reading = Patches.HudUnits.Reading(callback, raw, units);
                check(Math.Abs(reading.Number - expected) < 0.001f && reading.Unit == label,
                    $"HUD {callback} shows {expected} {label} from {raw}");
            }
            Expect("SpeedometerUpdated", 80.4672f, 50f, "mph");
            Expect("SteamMeterUpdated", 11f, 145.03774f, "psi");
            Expect("BrakePipeMeterUpdated", 1f, 0f, "psi");
            Expect("FireTemperatureUpdated", 100f, 212f, "°F");
            Expect("TenderCoalLevelUpdated", 907.18474f, 1f, "tons");
            var oil = Patches.HudUnits.Reading("TenderCoalLevelUpdated", 3785.4118f, units, fuelOil: true);
            check(Math.Abs(oil.Number - 1000f) < 0.001f && oil.Unit == "gal", "converted tender shows fuel oil in gallons");
            Expect("SandLevelMeterUpdated", 45.359237f, 100f, "lb");
            Expect("OilLevelMeterUpdated", 37.854118f, 10f, "gal");
            Expect("TenderWaterLevelUpdated", 3785.4118f, 1000f, "gal");
        }

        internal static void CheckDialTextureUpload(Action<bool, string> check)
        {
            var method = AccessTools.Method(typeof(Visuals.StokerGauges), nameof(Visuals.StokerGauges.DialFaceMaterial));
            var calls = PatchProcessor.GetOriginalInstructions(method)
                .Select(i => i.operand as MethodBase)
                .Where(m => m != null && m.DeclaringType == typeof(Texture2D))
                .Select(m => m.Name)
                .ToList();
            check(calls.Contains(nameof(Texture2D.SetPixels32)) && !calls.Contains(nameof(Texture2D.LoadRawTextureData)),
                "DialFaceMaterial uploads mip-0 pixels with SetPixels32 (never LoadRawTextureData on a mipmapped Texture2D)");
        }

        internal static void CheckSteamPressureGaugeFix(Action<bool, string> check)
        {
            S282GaugeChecks.Run(check);
            foreach (var id in new[] { "em_lms_8f_loc_black", "em_lms_8f_loc_grey" })
            {
                check(Visuals.SteamPressureGaugeFix.TryCalibrate(id, "boiler.PRESSURE", 0f, 28.85f, 1f, 0f, out var bMin, out var bMax)
                      && Math.Abs(bMin - 1f) < 1e-4f && Math.Abs(bMax - Visuals.SteamPressureGaugeFix.Lms375PsiAbsMaxBar) < 1e-4f,
                    $"{id}: boiler gauge calibrated from 0..28.85 to 1..26.86 bar abs (0–375 psi)");
                check(Visuals.SteamPressureGaugeFix.TryCalibrate(id, "steamEngine.STEAM_CHEST_PRESSURE", 0f, 25.85f, 1f, 0f, out var cMin, out var cMax)
                      && Math.Abs(cMin - 1f) < 1e-4f && Math.Abs(cMax - Visuals.SteamPressureGaugeFix.Lms375PsiAbsMaxBar) < 1e-4f,
                    $"{id}: steam chest gauge calibrated from 0..25.85 to 1..26.86 bar abs (0–375 psi)");
                check(!Visuals.SteamPressureGaugeFix.TryCalibrate(id, "boiler.PRESSURE", 1f, 26.85f, 1f, 0f, out _, out _),
                    $"{id}: leaves boiler gauge untouched if maker already sets minValue=1");
            }
            foreach (var id in new[] { "em_fowler_4f_44422", "em_fowler_4f_4027" })
            {
                check(Visuals.SteamPressureGaugeFix.TryCalibrate(id, "steamEngine.STEAM_CHEST_PRESSURE", 0f, 26.85f, 1f, 0f, out var cMin, out var cMax)
                      && Math.Abs(cMin - 1f) < 1e-4f && Math.Abs(cMax - Visuals.SteamPressureGaugeFix.Lms375PsiAbsMaxBar) < 1e-4f,
                    $"{id}: steam chest gauge calibrated from 0..26.85 to 1..26.86 bar abs (0–375 psi)");
                check(!Visuals.SteamPressureGaugeFix.TryCalibrate(id, "boiler.PRESSURE", 1f, 26.85f, 1f, 0f, out _, out _),
                    $"{id}: boiler gauge already at minValue=1 is untouched");
                check(!Visuals.SteamPressureGaugeFix.TryCalibrate(id, "boiler.PRESSURE", 0f, 26.85f, 1f, 0f, out _, out _),
                    $"{id}: does not touch boiler gauge (only chest gauge had 1-bar bug)");
            }
            check(!Visuals.SteamPressureGaugeFix.TryCalibrate("LocoS282A", "boiler.PRESSURE", 0f, 20f, 1f, 0f, out _, out _)
                  && !Visuals.SteamPressureGaugeFix.TryCalibrate("FEF-3", "steamEngine.STEAM_CHEST_PRESSURE", 0f, 26f, 1f, 0f, out _, out _),
                "unrelated locomotives are not altered by SteamPressureGaugeFix");
        }

        // Load an optional real companion in the checker only. Exercise both the public getters
        // and the subscription without touching a map, UMM startup, or the installed settings.
        internal static void Run(string path, Action<bool, string> check)
        {
            var assembly = Assembly.LoadFrom(path);
            var api = assembly.GetType("MurphyImperial.ImperialApi", true);
            var flags = new[] { "IsActive", "IsPressuresTempsWeightsActive", "IsSpeedActive", "IsLengthsActive" };
            check(flags.All(name => api.GetProperty(name)?.GetGetMethod()?.IsStatic == true
                && api.GetProperty(name).PropertyType == typeof(bool))
                && api.GetEvent("StateChanged")?.EventHandlerType == typeof(Action)
                && !typeof(Main).Assembly.GetReferencedAssemblies().Any(a => a.Name == ImperialLink.AssemblyName),
                "MurphyImperial has all four flags and StateChanged, with no RF assembly reference");
            var saved = Main.Settings;
            var savedMap = ImperialLink.MapName;
            try
            {
                ImperialLink.MapName = () => "MurphyBranchPoCRailroader";
                Main.Settings = new Settings();
                check(Main.Settings.Units == UnitMode.Auto && !ImperialLink.Readout.Imperial
                    && ImperialLink.Bind(assembly) && !ImperialLink.Readout.Imperial, "Auto defaults to metric when absent or inactive");
                var runtime = assembly.GetType("MurphyImperial.RuntimeState", true);
                var notify = (Action)runtime.GetField("StateChanged", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                var settings = runtime.GetProperty("Settings").GetValue(null);
                var enabled = settings.GetType().GetField("ConvertPressuresTempsWeights");
                var active = runtime.GetProperty("IsImperialActive");
                active.SetValue(null, true);
                notify();
                check(ImperialLink.Readout.Imperial && Items.ShovelfulWheel.Kg(1f).EndsWith(" lb"), "StateChanged switches live readouts to imperial on Murphy Branch");
                ImperialLink.MapName = () => null;
                check(!ImperialLink.Readout.Imperial && !ImperialLink.Lengths.Imperial && Items.ShovelfulWheel.Kg(1f).EndsWith(" kg"),
                    "Auto stays metric on the stock map with MurphyImperial active");
                ImperialLink.MapName = () => "EuroAlpsRoute";
                check(!ImperialLink.Readout.Imperial, "Auto stays metric on another custom map");
                Main.Settings.Units = UnitMode.Imperial;
                ImperialLink.MapName = () => null;
                check(ImperialLink.Readout.Imperial && ImperialLink.Lengths.Imperial && ImperialLink.Speed.Imperial, "Imperial works on the stock map");
                Main.Settings.Units = UnitMode.Auto;
                ImperialLink.MapName = () => "MurphyBranchPoCRailroader";
                Main.Settings.Units = UnitMode.Metric;
                check(!ImperialLink.Readout.Imperial, "Metric overrides the active companion");
                Main.Settings.Units = UnitMode.Auto;
                enabled.SetValue(settings, false);
                notify();
                check(!ImperialLink.Readout.Imperial && ImperialLink.Lengths.Imperial, "Auto follows pressure independently of distance");
                var speed = settings.GetType().GetField("ConvertSpeed");
                speed.SetValue(settings, false);
                notify();
                check(!ImperialLink.Speed.Imperial && ImperialLink.Lengths.Imperial, "HUD speed is independent of distance");
                speed.SetValue(settings, true);
                notify();
                check(ImperialLink.Speed.Imperial && !ImperialLink.Readout.Imperial, "HUD speed is independent of pressure");
                active.SetValue(null, false);
                enabled.SetValue(settings, true);
                notify();
                Main.Settings.Units = UnitMode.Imperial;
                check(ImperialLink.Readout.Imperial, "Imperial overrides the inactive companion");
            }
            finally
            {
                Main.Settings = saved;
                ImperialLink.MapName = savedMap;
            }
        }
    }
}
