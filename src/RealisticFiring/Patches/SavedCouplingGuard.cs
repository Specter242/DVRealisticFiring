using System;
using HarmonyLib;

namespace RealisticFiring.Patches
{
    // During load, the game restores a chain by looking for a nearby free
    // hook. A derailed consist can put both of its own ends within reach.
    // Merging a trainset with itself clears its car list before constructing
    // the replacement. Cleanup then throws in Split and the load stalls.
    [HarmonyPatch(typeof(CarsSaveManager), "RestoreCarConnections")]
    internal static class SavedCouplingGuard
    {
        [ThreadStatic] private static bool restoring;

        private static void Prefix(out bool __state)
        {
            __state = restoring;
            restoring = true;
        }

        private static void Finalizer(bool __state) => restoring = __state;

        internal static bool ClosesLoop(bool loading, Trainset current, Trainset candidate) =>
            loading && current != null && ReferenceEquals(current, candidate);

        // Reject the candidate before the game creates joints or connects
        // brake hoses. Leave normal coupling and already paired hooks alone.
        [HarmonyPatch(typeof(Coupler), nameof(Coupler.GetFirstCouplerInRange))]
        private static class NearbyHook
        {
            private static void Postfix(Coupler __instance, ref Coupler __result)
            {
                if (!restoring || __result == null || __instance.train == null || __result.train == null
                    || !ClosesLoop(restoring, __instance.train.trainset, __result.train.trainset))
                    return;
                if (__instance.state == ChainCouplerInteraction.State.Attached_Tight
                    || __instance.state == ChainCouplerInteraction.State.Attached_Loose)
                    __instance.state = ChainCouplerInteraction.State.Parked;
                Main.Mod.Logger.Warning($"Skipped a saved coupling between {__instance.train.ID} and {__result.train.ID}: already in the same train");
                __result = null;
            }
        }
    }
}
