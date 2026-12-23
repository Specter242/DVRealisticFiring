#if !PUBLIC_RELEASE
using System;
using System.Linq;
using System.Reflection;
using RealisticFiring.Core;

namespace RealisticFiring
{
    /// <summary>
    /// Optional, local to the player. The API folds its own map and mod
    /// activation into each flag, but MurphyImperial set to always on would
    /// turn RF imperial on the stock map too: Auto also needs the map loaded
    /// to be Murphy Branch, read from Mapify as the custom map sheds read it
    /// (<see cref="Shed.CustomMapSheds.LoadedMapName"/>). Metric and Imperial
    /// override it anywhere.
    /// </summary>
    internal static class ImperialLink
    {
        internal const string AssemblyName = "MurphyImperial";
        private static Func<bool> pressure, lengths, speed;
        private static bool autoPressure, autoLengths, autoSpeed;
        private static UnitMode Mode => Main.Settings?.Units ?? UnitMode.Auto;
        internal static DisplayUnits Readout => new DisplayUnits(Mode, Auto(autoPressure));
        internal static DisplayUnits Lengths => new DisplayUnits(Mode, Auto(autoLengths));
        internal static DisplayUnits Speed => new DisplayUnits(Mode, Auto(autoSpeed));

        /// <summary>Mapify's loaded map, null on the game's own map; replaced by the adapter check.</summary>
        internal static Func<string> MapName = Shed.CustomMapSheds.LoadedMapName;

        private static bool Auto(bool flag) =>
            flag && Mode == UnitMode.Auto && DisplayUnits.AutoImperial(true, MapName());

        // A card cached for a second must also refresh on either unit preference changing.
        internal static (bool Pressure, bool Distance) DisplayKey => (Readout.Imperial, Lengths.Imperial);

        // Start runs after UMM has loaded the mods. Like RF, the subscription lasts for this session.
        // Info.json does not order RF after the units mod, so one loaded later still binds when it loads.
        internal static void Start()
        {
            var loaded = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == AssemblyName);
            if (loaded != null)
                Bind(loaded);
            else
                AppDomain.CurrentDomain.AssemblyLoad += BindLate;
        }

        private static void BindLate(object sender, AssemblyLoadEventArgs e)
        {
            if (e.LoadedAssembly.GetName().Name != AssemblyName)
                return;
            AppDomain.CurrentDomain.AssemblyLoad -= BindLate;
            Bind(e.LoadedAssembly);
        }

        internal static bool Bind(Assembly assembly)
        {
            if (assembly == null || pressure != null)
                return false;
            try
            {
                var api = assembly.GetType("MurphyImperial.ImperialApi", true);
                Func<bool> Flag(string name) => (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),
                    api.GetProperty(name, BindingFlags.Static | BindingFlags.Public).GetGetMethod());
                var readPressure = Flag("IsPressuresTempsWeightsActive");
                var readLengths = Flag("IsLengthsActive");
                var readSpeed = Flag("IsSpeedActive");
                api.GetEvent("StateChanged").AddEventHandler(null, (Action)Refresh);
                pressure = readPressure;
                lengths = readLengths;
                speed = readSpeed;
                Refresh();
                return true;
            }
            catch (Exception ex)
            {
                Main.Mod?.Logger.Warning("Cannot bind the imperial units mod, Auto uses metric. " + ex.Message);
                return false;
            }
        }

        private static void Refresh()
        {
            try
            {
                autoPressure = pressure();
                autoLengths = lengths();
                autoSpeed = speed();
            }
            catch (Exception ex)
            {
                autoPressure = autoLengths = autoSpeed = false;
                Main.Mod?.Logger.Warning("Cannot read the imperial units mod, Auto uses metric. " + ex.Message);
            }
        }
    }
}
#endif
