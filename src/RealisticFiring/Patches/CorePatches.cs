using System;
using System.Collections.Generic;
using System.Linq;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// The patches a part of the simulation can't work without (#450). Patch
    /// classes are applied one by one and a failed one is passed over
    /// (<see cref="Main.PatchEachClass"/>), which is right for a cab fitting
    /// or a tool. A firebox, an injector or the cylinders with only some of
    /// their patches mix the mod's steam with the game's: with one of these
    /// out, that part is left as the game has it for the session.
    /// </summary>
    internal static class CorePatches
    {
        private static readonly Type[] FireboxPatches = { typeof(FireboxDefinitionPatch), typeof(SimControllerPatch) };

        // The oil fire is built by the coal fire's patch and drawn through the stoker's; a stock engine's feed by its
        // own; and its valves and peep hole, without which it can't be worked or lit, by the controls'.
        private static readonly Type[] OilBurnerPatches =
        {
            typeof(FireboxDefinitionPatch), typeof(SimControllerPatch), typeof(StokerDefinitionPatch), typeof(StockOilBurnerPatch),
            typeof(OilControlsPatch),
        };

        private static readonly Type[] InjectorPatches = { typeof(InjectorPatch), typeof(InjectorSteamPatch), typeof(SimControllerPatch) };

        private static readonly Type[] CylinderPatches =
        {
            typeof(CylinderAdmissionPatch), typeof(CylinderMeanTorquePatch), typeof(CylinderPistonForcePatch), typeof(SuperheaterTickPatch),
            typeof(CylinderExhaustPatch), typeof(CylinderLeakSteamPatch), typeof(SteamPathChestPatch), typeof(SimControllerPatch),
        };

        // What a player's own hands, eyes and ears have: players may differ in these.
        private static readonly Type[] OnesOwn =
        {
            typeof(BlowdownSoundPatch), typeof(CabRopePatch), typeof(FireDoorPickPatch), typeof(HeldLeverScrollPatch), typeof(HudStaleGaugeGuard),
            typeof(LeverFeelPatch), typeof(LeverNotchScrollPatch), typeof(NotchScrollPatch), typeof(RotaryScrollPatch), typeof(ShovelHoverPatch),
            typeof(SmokeReaderInitPatch), typeof(SmokeReaderUpdatePatch),
        };

        // As much of the names as goes into a guest's first word to the host.
        private const int MostNamed = 400;

        /// <summary>Whether the realistic fireboxes' patches are all in.</summary>
        internal static bool Fireboxes { get; private set; } = true;

        /// <summary>Whether the realistic oil burners' patches are all in.</summary>
        internal static bool OilBurners { get; private set; } = true;

        /// <summary>Whether the realistic injectors' patches are all in.</summary>
        internal static bool Injectors { get; private set; } = true;

        /// <summary>Whether the realistic cylinders' patches are all in.</summary>
        internal static bool Cylinders { get; private set; } = true;

        /// <summary>The parts left stock for a failed patch, as "the fireboxes, the injectors"; null for none. Every player's must be the host's.</summary>
        internal static string LeftStock { get; private set; }

        /// <summary>
        /// For the players' games to compare: the parts left stock and every failed patch but those of a player's own
        /// hands and view, or "none". The parts alone can be the same where the engines are not: an oil burner is
        /// left stock for its own patch, or for the stoker's, which a coal engine has too.
        /// </summary>
        internal static string Compared { get; private set; } = "none";

        /// <summary>
        /// Notes the patch classes that <paramref name="failed"/>, by full name. Returns the parts left stock for
        /// them, for the log, or null for none.
        /// </summary>
        internal static string Note(IEnumerable<string> failed)
        {
            var missing = new HashSet<string>(failed);
            bool In(Type[] patches) => !patches.Any(p => missing.Contains(p.FullName));
            Fireboxes = In(FireboxPatches);
            OilBurners = In(OilBurnerPatches);
            Injectors = In(InjectorPatches);
            Cylinders = In(CylinderPatches);
            var stock = new List<string>();
            if (!Fireboxes)
                stock.Add("the fireboxes");
            if (!OilBurners)
                stock.Add("the oil burners");
            if (!Injectors)
                stock.Add("the injectors");
            if (!Cylinders)
                stock.Add("the cylinders");
            LeftStock = stock.Count > 0 ? string.Join(", ", stock) : null;
            // With them, those that tell a guest's game whether its host built an engine for coal or oil.
            var own = typeof(CorePatches).Namespace + ".";
            var named = missing.Where(m => m.StartsWith(own, StringComparison.Ordinal) ? OnesOwn.All(p => p.FullName != m) : Sim.StockOilConversion.SpawnPatches.Any(p => p.FullName == m))
                .Select(m => m.Substring(m.LastIndexOf('.') + 1)).OrderBy(m => m, StringComparer.Ordinal).ToList();
            var names = string.Join(" ", named);
            Compared = named.Count == 0 ? "none" : $"{LeftStock ?? "none"} ({named.Count} failed: {(names.Length > MostNamed ? $"{names.Substring(0, MostNamed)}... #{Mark(names):x8}" : names)})";
            return LeftStock;
        }

        // The whole list in a few letters (FNV-1a), the same in every game, for a list too long to send.
        private static uint Mark(string names)
        {
            var mark = 2166136261u;
            foreach (var c in names)
                mark = unchecked((mark ^ c) * 16777619u);
            return mark;
        }
    }
}
