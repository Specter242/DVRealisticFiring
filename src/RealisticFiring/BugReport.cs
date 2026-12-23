using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using DV.Utils;
using RealisticFiring.Sim;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring
{
    /// <summary>
    /// What a bug report needs and seldom has (#446): the versions, the settings
    /// changed from their defaults, the session, the engine, and what has
    /// failed. The settings go in the log at the start; the rest is copied from
    /// the settings' General page. Nothing of the player's: no names, no paths.
    /// </summary>
    internal static class BugReport
    {
        /// <summary>The settings that differ from how the mod comes, "Name=value" each; keys, one-time notes and pressed buttons aside.</summary>
        internal static string Changed(Settings settings)
        {
            var fresh = new Settings();
            var changed = typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => (f.FieldType.IsEnum || f.FieldType.IsPrimitive) && !NotAsked(f.Name))
                .Where(f => !Equals(f.GetValue(settings), f.GetValue(fresh)))
                .Select(f => $"{f.Name}={Convert.ToString(f.GetValue(settings), System.Globalization.CultureInfo.InvariantCulture)}")
                .ToList();
            return changed.Count > 0 ? string.Join(", ", changed) : "all as they come";
        }

        private static bool NotAsked(string name) =>
            name.StartsWith("Give", StringComparison.Ordinal) || name.StartsWith("Told", StringComparison.Ordinal)
            || name == nameof(Settings.Difficulty) || name == nameof(Settings.KeysVersion) || name == nameof(Settings.DefaultsVersion)
            || name == nameof(Settings.RenewBoilerNow) || name == nameof(Settings.ShowAddedControls) || name == nameof(Settings.OverlayPage);

        /// <summary>The report the player pastes.</summary>
        internal static string Text()
        {
            var report = new StringBuilder();
            void Line(string what, Func<string> read)
            {
                string said;
                try { said = read(); }
                catch (Exception e) { said = $"not read ({e.GetType().Name})"; }
                if (said != null)
                    report.Append(what).Append(": ").Append(said).Append('\n');
            }
            Line("Realistic Firing", () => $"{Main.Mod.Info.Version}, game {Application.version}, Unity Mod Manager {UnityModManager.version}{(VRManager.IsVREnabled() ? ", VR" : "")}");
            Line("Session", () => !Net.InSession ? "single player" : Net.IsGuest ? "multiplayer, guest" : "multiplayer, host");
            Line("Settings changed", () => Changed(Main.Settings));
            Line("Engine", Engine);
            Line("Patches not applied", () => Main.FailedPatches.Count > 0 ? string.Join(", ", Main.FailedPatches) : null);
            Line("Errors this session", () => Faults.Places > 0 ? "\n" + Faults.Summary() : "none caught");
            Line("Mods on", () => string.Join(", ", UnityModManager.modEntries.Where(m => m.Active).Select(m => $"{m.Info.Id} {m.Info.Version}")));
            return report.ToString();
        }

        private static string Engine()
        {
            var car = PlayerManager.Car != null ? PlayerManager.Car : PlayerManager.LastLoco;
            if (car == null)
                return "none";
            var fire = FireboxRegistry.TryGet(car, out _) ? "coal fire" : RealisticOilFirebox.TryGet(car, out _) ? "oil fire" : "the game's own fire";
            return $"{car.ID}, {car.carLivery?.id}, {fire}{(PlayerManager.Car == car ? "" : " (last driven)")}";
        }
    }
}
