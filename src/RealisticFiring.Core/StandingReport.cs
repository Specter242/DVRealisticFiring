using System.Collections.Generic;
using System.Linq;

namespace RealisticFiring.Core
{
    /// <summary>One of the player's engines after a clock skip, for the notice (<see cref="StandingEngine"/>).</summary>
    public readonly struct StandingReport
    {
        /// <summary>More engines than this are counted, not named.</summary>
        public const int MostNamed = 3;

        /// <param name="name">The engine's number.</param>
        /// <param name="fire">What became of its fire.</param>
        /// <param name="pressure">Its boiler's pressure, as the cab gauge shows it, in the player's unit.</param>
        /// <param name="action">What was done for it, or what befell it, in place of its fire's fate.</param>
        /// <param name="plugMelted">Its fusible plug melted: told first, and never merely counted.</param>
        public StandingReport(string name, StandingFire fire, string pressure, string action = null, bool plugMelted = false)
        {
            PlugMelted = plugMelted;
            Name = name;
            Fire = fire;
            Pressure = pressure;
            Action = action;
        }

        public bool PlugMelted { get; }
        public string Action { get; }
        public string Name { get; }
        public StandingFire Fire { get; }
        public string Pressure { get; }

        /// <summary>The line the player is shown.</summary>
        public static string Line(IReadOnlyList<StandingReport> engines)
        {
            var worstFirst = engines.OrderByDescending(e => e.PlugMelted).ToList();
            var line = string.Join("; ", worstFirst.Take(MostNamed).Select(e => $"{e.Name}: {e.Action ?? Said(e.Fire)}, {e.Pressure}"));
            var more = engines.Count - MostNamed;
            var melted = worstFirst.Skip(MostNamed).Count(e => e.PlugMelted);
            return more > 0 ? $"{line}; and {more} more{(melted > 0 ? $", {melted} with the plug melted" : "")}" : line;
        }

        private static string Said(StandingFire fire)
        {
            switch (fire)
            {
                case StandingFire.In: return "fire still in";
                case StandingFire.LowWater: return "fire died down, water low";
                case StandingFire.ShutOff: return "burner shut off";
                default: return "fire burned out";
            }
        }
    }
}
