using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DV.HUD;
using HarmonyLib;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// Stops the game's loco HUD from throwing on gauges it no longer shows
    /// (tracker #365, #366, #368; players' logs from 2026-12-13). A cab's
    /// InteriorControlsManager subscribes its gauges to the HUD in Start
    /// whenever the HUD is open, even when the HUD already subscribed that cab
    /// through HUDChanged or shows another engine. The HUD later unsubscribes
    /// only once, so a handler stays behind. When the HUD closes or moves to
    /// another engine it clears its controls, and every update from the
    /// leftover gauges then throws a NullReferenceException: the stock brake
    /// gauges and speedometer every frame, and any mod that sets an indicator
    /// port, such as the firebox's temperature, mid-step. This skips the HUD's
    /// gauge and control handlers while it has no controls. Each handler reads
    /// those controls first, so the skip changes nothing the HUD shows; it
    /// refreshes every gauge when it opens again.
    /// </summary>
    [HarmonyPatch]
    internal static class HudStaleGaugeGuard
    {
        private static bool reported;

        private static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(LocoHUDProvider))
                .Where(m => !m.IsStatic && m.ReturnType == typeof(void) && m.Name.EndsWith("Updated") && m.GetParameters().Length == 1);

        private static bool Prefix(object ___locoControls)
        {
            if (___locoControls is UnityEngine.Object controls && controls)
                return true;
            if (!reported)
            {
                reported = true;
                Main.Mod?.Logger.Log("The game's loco HUD kept a gauge from a cab it no longer shows; " +
                                    "its updates are skipped until the HUD shows an engine again (a stock HUD fault, harmless).");
            }
            return false;
        }
    }
}
