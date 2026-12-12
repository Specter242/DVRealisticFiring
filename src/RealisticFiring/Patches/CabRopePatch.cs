using HarmonyLib;
using Obi;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// Keeps each cab's whistle cord to itself. The cord hangs from, and is
    /// taken hold of by, small colliders under its own rope solver, and the
    /// game enters each in every rope solver in the world. With one cab loaded
    /// at a time that is its own; with the nearby cabs kept loaded
    /// (CabPreload) it is every loaded cab's. Each solver works in its own
    /// cab's space and a collider holds only one such place, so the colliders
    /// could stand wrong for their own cord. And the hand's, idle between
    /// pulls, was not taken out of the other cabs' as its cab unloaded, only its
    /// entry in the game's list: pulling one of those cords then threw at every
    /// physics step, before the hand was found to touch it and before the rope
    /// finished its step. The cord went stiff and would not blow (kadengamesj,
    /// Discord, 2026-12-05, 1,064 times in the log; tracker #319).
    /// </summary>
    [HarmonyPatch(typeof(ObiColliderBase), nameof(ObiColliderBase.RegisterInSolver))]
    internal static class CabRopePatch
    {
        private static bool Prefix(ObiColliderBase __instance, ObiSolver solver)
        {
            var own = __instance.GetComponentInParent<ObiSolver>();
            return own == null || own == solver;
        }
    }
}
