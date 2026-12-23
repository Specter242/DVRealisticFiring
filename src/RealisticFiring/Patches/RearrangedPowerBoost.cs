using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Sim;

namespace RealisticFiring.Patches
{
    // Rearranged S282 3.3.3 validates and edits a native Firebox in PowerBoost.Bind/WriteFirebox.
    // Give that lookup alone a stable native view. It never enters the simulation or the save.
    // The maker still owns eligibility, boiler checks, damage curve, flow, rollback and pool reset.
    internal static class RearrangedPowerBoost
    {
        private static bool tried;

        // Wait for the first S282 graph so both mods have loaded in either UMM order.
        internal static void Install()
        {
            if (tried)
                return;
            tried = true;
            try
            {
                var type = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("RearrangedS282.PowerBoost")).FirstOrDefault(t => t != null);
                if (type == null)
                    return;
                var bind = AccessTools.DeclaredMethod(type, "Bind", new[] { typeof(TrainCar) });
                var write = AccessTools.DeclaredMethod(type, "WriteFirebox", new[] { typeof(float), typeof(float), typeof(float) });
                if (bind == null || write == null || AccessTools.DeclaredField(type, "firebox")?.FieldType != typeof(Firebox))
                    return;
                var harmony = new Harmony(Main.Mod.Info.Id);
                var written = new HarmonyMethod(typeof(RearrangedPowerBoost), nameof(Written));
                var lookup = new HarmonyMethod(typeof(RearrangedPowerBoost), nameof(Bind));
                try
                {
                    harmony.Patch(write, postfix: written);
                    harmony.Patch(bind, transpiler: lookup);
                }
                catch
                {
                    // Remove just our pair, including a transpiler registered before compilation failed.
                    try { harmony.Unpatch(bind, lookup.method); }
                    finally { harmony.Unpatch(write, written.method); }
                    throw;
                }
            }
            catch (Exception ex)
            {
                Main.Mod.Logger.LogException("Rearranged S282 power boost compatibility unavailable", ex);
            }
        }

        private static IEnumerable<CodeInstruction> Bind(IEnumerable<CodeInstruction> instructions)
        {
            var lookup = AccessTools.Method(typeof(Enumerable), nameof(Enumerable.OfType)).MakeGenericMethod(typeof(Firebox));
            var code = instructions.ToList();
            var call = code.Single(i => i.Calls(lookup));
            call.operand = AccessTools.Method(typeof(RearrangedPowerBoost), nameof(Fireboxes));
            return code;
        }

        internal static IEnumerable<Firebox> Fireboxes(IEnumerable components)
        {
            foreach (var component in components)
            {
                if (component is Firebox native)
                    yield return native;
                else if (component is RealisticFirebox fire)
                    yield return fire.BoostView;
            }
        }

        internal static void Written(Firebox ___firebox, float __0)
        {
            if (___firebox is View view)
                view.Owner.SetCapacity(__0);
        }

        internal sealed class View : Firebox
        {
            internal readonly RealisticFirebox Owner;

            internal View(RealisticFirebox owner, LocoSim.Definitions.FireboxDefinition definition)
                : base(definition) => Owner = owner;
        }
    }
}
