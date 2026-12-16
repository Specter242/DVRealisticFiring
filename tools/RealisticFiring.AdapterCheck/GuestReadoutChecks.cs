using System;
using System.Collections.Generic;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// A multiplayer guest's boiler readouts (DV Discord, 2026-11-21: on a
    /// guest the F6 and tablet boiler pressure and water temperature did not
    /// update). A guest's boiler vessel is a shadow the Multiplayer mod never
    /// ticks; the host's figures reach the guest on the boiler's read-out
    /// ports. The rigs, the F6 and tablet BOILER gauge, and the readings API
    /// follow those ports on a guest, in the vessel's units (absolute bar,
    /// °C), and the host still reads its vessel.
    /// </summary>
    internal static class GuestReadoutChecks
    {
        internal static void Run(SimGameParams gameParams, Action<bool, string> check)
        {
            var savedClient = Net.ClientCheck;
            var savedSettings = Main.Settings;
            try
            {
                Main.Settings = new Settings();
                // A boiler as the 8F's, its vessel standing at its spawn, 15 bar absolute.
                var setup = Program.Lms8FInjectorSetup(gameParams);
                var boiler = setup.Boiler;
                InjectorRig.TryCreate(null, boiler, "em_lms_8f_loc_black", setup.Components, out _);
                InjectorRig.TryGet(boiler, out var rig);
                var water = BoilerWaterRig.Create(boiler, null, BoilerWaterRig.Guard.None);
                var vessel = InjectorRig.VesselOf(boiler);
                var gauges = AccessTools.Method(typeof(FireOverlay), "WaterGauges");
                var api = AccessTools.Method(typeof(Api), "Boiler");
                FireOverlay.Gauge Shown()
                {
                    var card = new FireOverlay.Card();
                    gauges.Invoke(null, new object[] { card, rig, water });
                    return card.Gauges[3];
                }
                Dictionary<string, object> Read() => (Dictionary<string, object>)api.Invoke(null, new object[] { rig, water });
                bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;

                // The host's boiler working at 10.2 bar absolute, its water at
                // 181 °C, as the Multiplayer mod copies its ports; the guest's
                // shadow vessel still at its spawn.
                Net.ClientCheck = () => true;
                boiler.pressureReadOut.Value = 10.2f;
                boiler.temperatureReadOut.Value = 181f;
                boiler.waterMassReadOut.Value = vessel.mass;
                var working = Shown();
                var read = Read();
                check(rig != null && Near(rig.BoilerPressure, 10.2f) && Near(water.BoilerPressure, 10.2f) && Near(water.WaterTemperature, 181f)
                      && !water.BelowBoilingNow && Math.Abs(vessel.pressure - 10.2f) > 1f,
                    $"on a guest the injectors' and boiler's pressure and water follow the host's ports, not the shadow vessel at {vessel.pressure:F1} bar");
                check(working.Text == "9.2 bar" && Near(FireOverlay.GaugePressure(rig, water), 9.2f)
                      && Near((float)read["pressureBar"], 9.2f) && Near((float)read["waterC"], 181f) && !(bool)read["heating"],
                    $"on a guest the F6 and tablet BOILER gauge reads the host's gauge pressure ('{working.Text}') and so does the readings API");

                Main.Settings.Units = Core.UnitMode.Imperial;
                var psi = Shown();
                check(psi.Text == "133.4 psi" && Near(psi.Value, working.Value) && Near((float)Read()["pressureBar"], 9.2f),
                    "switching F6 and the tablet in place keeps gauge fill and the API in native units");
                Main.Settings.Units = Core.UnitMode.Auto;

                // The host's boiler heating from cold: the gauge at nothing, its water at 60 °C.
                boiler.pressureReadOut.Value = 1.01f;
                boiler.temperatureReadOut.Value = 60f;
                var heating = Shown();
                read = Read();
                check(water.BelowBoilingNow && heating.Text == "water 60 °C" && (bool)read["heating"] && Near((float)read["waterC"], 60f),
                    $"on a guest a boiler heating from cold shows the host's water temperature ('{heating.Text}')");

                Main.Settings.Units = Core.UnitMode.Imperial;
                check(Shown().Text == "water 140 °F" && Near((float)Read()["waterC"], 60f),
                    "cold boiler shows Fahrenheit and preserves API Celsius");
                Main.Settings.Units = Core.UnitMode.Metric;
                check(Shown().Text == heating.Text, "Metric restores the same reading on the loaded rig");

                // Joined, before the host's first ports: no gauge below nothing.
                boiler.pressureReadOut.Value = 0f;
                check(Near(rig.BoilerPressure, 1f) && Near(FireOverlay.GaugePressure(rig, water), 0f),
                    "on a guest a pressure port not yet heard from the host reads as the atmosphere, the gauge at nothing");

                // The host reads its own vessel, whatever the ports say.
                boiler.pressureReadOut.Value = 10.2f;
                boiler.temperatureReadOut.Value = 60f;
                Net.ClientCheck = () => false;
                var host = Shown();
                check(Near(rig.BoilerPressure, vessel.pressure) && Near(water.BoilerPressure, vessel.pressure)
                      && Near(water.WaterTemperature, vessel.waterTemp) && host.Text == $"{vessel.pressure - 1f:F1} bar",
                    $"the host's readouts still come from its boiler's vessel ('{host.Text}')");
            }
            finally
            {
                Net.ClientCheck = savedClient;
                Main.Settings = savedSettings;
            }
        }
    }
}
