using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityModManagerNet;

namespace RealisticFiring
{
    /// <summary>
    /// A setting as its Draw attribute tells it, for the mod's own window
    /// (<see cref="SettingsMenu"/>). The Comms Tablet reads the same
    /// attributes, so a row says the same in both (#448).
    /// </summary>
    internal sealed class SettingsText
    {
        private const string RestartMark = " (restart)";
        private static readonly string[] Units = { "×", "%", "kg" };

        private static readonly Dictionary<string, SettingsText> Rows = typeof(Settings).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .Select(f => (f.Name, Draw: f.GetCustomAttributes(typeof(DrawAttribute), false).OfType<DrawAttribute>().LastOrDefault()))
            .Where(f => f.Draw != null)
            .ToDictionary(f => f.Name, f => new SettingsText(f.Draw), StringComparer.Ordinal);

        internal readonly string Label, Unit, Help;
        internal readonly bool Restart;
        internal readonly float Min, Max;
        internal readonly int Precision;

        private SettingsText(DrawAttribute draw)
        {
            Label = draw.Label;
            Restart = Label.EndsWith(RestartMark, StringComparison.Ordinal);
            if (Restart)
                Label = Label.Substring(0, Label.Length - RestartMark.Length);
            Unit = Units.FirstOrDefault(u => Label.EndsWith(", " + u, StringComparison.Ordinal)) ?? "";
            if (Unit.Length > 0)
                Label = Label.Substring(0, Label.Length - Unit.Length - 2);
            // Broken for Unity Mod Manager's tooltip box, which does not wrap; the window's labels do.
            Help = (draw.Tooltip ?? "").Replace("\n", " ");
            Min = (float)draw.Min;
            Max = (float)draw.Max;
            Precision = draw.Precision;
        }

        /// <summary>The row of the field named <paramref name="field"/>.</summary>
        internal static SettingsText Of(string field) => Rows[field];
    }
}
