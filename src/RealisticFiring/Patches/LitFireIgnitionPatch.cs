using DV.Simulation.Cars;
using HarmonyLib;
using RealisticFiring.Sim;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// The stock fire's look lights itself when a cab loads with the fire
    /// already on, and in doing so asks the firebox to ignite. A lit fire
    /// needs no ignition: on an RF firebox the request would restart the
    /// lighter, and on a multiplayer guest it went to the host as a lighter
    /// request (the dvmp.18 harness saw the guest's ignition port at 1
    /// against the host's 0). The request is dropped while the fire is on.
    /// </summary>
    [HarmonyPatch(typeof(FireboxSimController), nameof(FireboxSimController.Ignite))]
    internal static class LitFireIgnitionPatch
    {
        private static bool Prefix(FireboxSimController __instance)
        {
            if (!__instance || !__instance.IsFireOn) return true;
            var car = TrainCar.Resolve(__instance.gameObject);
            return !(FireboxRegistry.TryGet(car, out _) || RealisticOilFirebox.TryGet(car, out _));
        }
    }
}
