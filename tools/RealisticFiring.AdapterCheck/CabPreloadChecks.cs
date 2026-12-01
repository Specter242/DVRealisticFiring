using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The kept cabs (Visuals/CabPreload.cs) patch the game's detail steps,
    /// cab loading, cab keyboard control and whistle cord force, and read the
    /// cord's private solver; a game update that renames one fails only in a
    /// roundhouse, so each patch is applied here and taken off again.
    /// </summary>
    internal static class CabPreloadChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var patches = typeof(CabPreload).GetNestedTypes(BindingFlags.NonPublic)
                .Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
                .ToList();
            var failed = new List<string>();
            var harmony = new Harmony("RealisticFiring.AdapterCheck.CabPreload");
            foreach (var patch in patches)
            {
                try
                {
                    if (harmony.CreateClassProcessor(patch).Patch().Count == 0)
                        failed.Add($"{patch.Name} (nothing patched)");
                }
                catch (Exception e)
                {
                    failed.Add($"{patch.Name} ({(e.InnerException ?? e).Message})");
                }
            }
            harmony.UnpatchAll(harmony.Id);
            var names = patches.Select(p => p.Name).ToList();
            var expected = new[] { "SetLodPatch", "UnloadPatch", "LoadPatch", "KeysPatch", "FixedKeysPatch", "RopeForcePatch", "WhistleSettlePatch" };
            check(failed.Count == 0 && expected.All(names.Contains),
                "the kept cabs' patches on the detail steps, cab loading, cab keys, whistle cord force and woken cord's whistle apply"
                + (failed.Count > 0 ? $" (not: {string.Join("; ", failed)})" : "")
                + (expected.All(names.Contains) ? "" : $" (missing: {string.Join(", ", expected.Except(names))})"));
        }
    }
}
