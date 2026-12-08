using System;
using System.Collections.Generic;

namespace RealisticChuffs.Core
{
    /// <summary>
    /// An engine's own figures for its exhaust beyond the game's engine
    /// definition: the prototype's cylinders where they differ from the
    /// game's, its steam, and its working pressure.
    /// </summary>
    public struct ChuffEngine
    {
        /// <summary>The prototype's bore and stroke, m; 0 takes the game's engine definition's.</summary>
        public float PrototypeBore;
        public float PrototypeStroke;

        /// <summary>Saturated steam (no superheater), or its full superheat over saturation, °C.</summary>
        public bool Saturated;
        public float FullSuperheat;

        /// <summary>The boiler's working pressure, bar absolute (the safety valve's lift); 0 unknown.</summary>
        public float WorkingPressure;

        /// <summary>
        /// The figures the exhaust is built from (<see cref="ExhaustSpecs"/>),
        /// given the game's engine definition and the stacks counted on the car.
        /// </summary>
        public ExhaustFigures Figures(int cylinders, float bore, float stroke, int stacks) => new ExhaustFigures
        {
            Cylinders = cylinders,
            Bore = PrototypeBore > 0f ? PrototypeBore : bore,
            Stroke = PrototypeStroke > 0f ? PrototypeStroke : stroke,
            Saturated = Saturated,
            FullSuperheat = Saturated ? 0f : FullSuperheat,
            WorkingPressure = WorkingPressure,
            Stacks = stacks,
        };
    }

    /// <summary>
    /// The engines the synthesized chuffs are heard on in Realistic Chuffs,
    /// each with its figures: every steam engine Realistic Firing fires, the
    /// stock S282 and S060 and the modded engines it lists, with the figures
    /// of its locomotive profiles, so an engine sounds the same in either mod.
    /// Realistic Firing reads its own profiles (and any maker fits); its
    /// adapter check holds this table to them. Never the GS-4 or the C-16:
    /// Realistic Firing leaves them stock. Realistic Chuffs voices them, and
    /// every steamer this table doesn't list, from the game's own figures
    /// (EveryEngine).
    /// </summary>
    public static class ChuffEngines
    {
        private static readonly HashSet<string> Stock = new HashSet<string>(StringComparer.Ordinal) { "S040F", "S484-841A" };

        /// <summary>The car types left stock, whatever their livery: the C-16 and the GS-4.</summary>
        public static IReadOnlyCollection<string> LeftStock => Stock;

        private static ChuffEngine Superheated(float fullSuperheat, float lift) =>
            new ChuffEngine { FullSuperheat = fullSuperheat, WorkingPressure = lift };

        private static readonly Dictionary<string, ChuffEngine> ByLivery = new Dictionary<string, ChuffEngine>(StringComparer.Ordinal)
        {
            // The stock S282, as the USRA light Mikado (26 by 30 in.), a Type A superheater.
            ["LocoS282A"] = new ChuffEngine { PrototypeBore = 0.660f, PrototypeStroke = 0.762f, FullSuperheat = 136f, WorkingPressure = 15.0f },
            // The stock S060, as the USATC S100 (16-1/2 by 24 in.), saturated.
            ["LocoS060"] = new ChuffEngine { PrototypeBore = 0.419f, PrototypeStroke = 0.610f, Saturated = true, WorkingPressure = 15.5f },
            ["Jk3A"] = Superheated(0f, 15.0f),
            ["S464-730"] = Superheated(175f, 20.3f),
            ["FEF-3"] = Superheated(158f, 21.7f),
            ["S484-840A"] = Superheated(158f, 21.7f),
            ["em_lms_8f_loc_black"] = Superheated(100f, 16.5f),
            ["em_lms_8f_loc_grey"] = Superheated(100f, 16.5f),
            ["em_fowler_4f_44422"] = Superheated(130f, 13.3f),
            ["em_fowler_4f_4027"] = Superheated(130f, 13.3f),
            ["S2102-870"] = Superheated(195f, 17.3f),
            ["S2102-720"] = Superheated(150f, 15.0f),
            ["S260N-580A"] = Superheated(0f, 12.0f),
            ["S040N-270"] = Superheated(0f, 10.0f),
            ["S0440NG-890"] = Superheated(0f, 13.5f),
            ["S440NCF-400A"] = Superheated(0f, 11.5f),
            // The oil-fired Santa Fe 2901, a Type E superheater.
            ["A.T.&S.F. 2901-A"] = Superheated(180f, 21.5f),
        };

        /// <summary>Every livery the synthesized chuffs are heard on.</summary>
        public static IReadOnlyCollection<string> Liveries => ByLivery.Keys;

        /// <summary>Whether the synthesized chuffs are heard on <paramref name="livery"/> of <paramref name="carType"/>.</summary>
        public static bool Voices(string livery, string carType = null) =>
            livery != null && !Stock.Contains(livery) && (carType == null || !Stock.Contains(carType)) && ByLivery.ContainsKey(livery);

        /// <summary><paramref name="livery"/>'s figures, if the synthesized chuffs are heard on it.</summary>
        public static bool TryGet(string livery, out ChuffEngine engine)
        {
            engine = default;
            return Voices(livery) && ByLivery.TryGetValue(livery, out engine);
        }
    }
}
