using System;
using System.Linq;
using System.Reflection;
using DV.Interaction;
using DV.Items;
using DV.Simulation.Cars;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Patches;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Each throw and rake lands where it was aimed at its moment (#52): the
    /// game's order of a desktop shovel's use (the click asks
    /// <c>IsUseCompatible</c> and starts the thrust; its end calls
    /// <c>HandleUse</c>, which puts the coal in at once), and the mod's patches
    /// that hold the click's aim and hand it to the firebox before the coal
    /// goes in; in VR, the throw aimed by the blade just before the game's
    /// unload into the firebox.
    /// </summary>
    internal static class ThrowAimChecks
    {
        private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        internal static void Run(Action<bool, string> check)
        {
            // The game: the click's frame asks IsUseCompatible and starts the thrust (no hover that frame); the
            // thrust's end (WorkStopped, wired in Awake) calls HandleUse; HandleUse unloads into the firebox, which
            // moves the coal through TransferCoal at once.
            var handler = typeof(InsertItemIntoTargetHandler);
            check(CallsIn(AccessTools.DeclaredMethod(handler, "DoRaycastLogic"), typeof(IItemUse), nameof(IItemUse.IsUseCompatible))
                  && CallsIn(AccessTools.DeclaredMethod(handler, "DoRaycastLogic"), typeof(ItemWorkingAnimation), nameof(ItemWorkingAnimation.StartAnimating)),
                "the game's click asks IsUseCompatible and starts the item's thrust (InsertItemIntoTargetHandler.DoRaycastLogic)");
            check(handler.GetNestedTypes(BindingFlags.NonPublic).SelectMany(t => t.GetMethods(Declared)).Concat(handler.GetMethods(Declared))
                      .Any(m => m.Name.Contains("Awake") && CallsIn(m, typeof(IItemUse), nameof(IItemUse.HandleUse))),
                "the thrust's end calls HandleUse (InsertItemIntoTargetHandler's WorkStopped handler)");
            var unloadFirebox = AccessTools.DeclaredMethod(typeof(ShovelNonPhysicalCoal), "UnloadCoal", new[] { typeof(FireboxSimController) });
            check(unloadFirebox != null && CallsIn(AccessTools.DeclaredMethod(typeof(ShovelNonPhysicalCoal), nameof(ShovelNonPhysicalCoal.HandleUse)), unloadFirebox)
                  && CallsIn(unloadFirebox, typeof(FireboxSimController), nameof(FireboxSimController.TransferCoal)),
                "the shovel's HandleUse unloads into the firebox through TransferCoal at once, so an aim noted just before it is the throw's");
            check(CallsIn(AccessTools.DeclaredMethod(typeof(ShovelNonPhysicalCoal), "OnShovelUsed"), unloadFirebox),
                "in VR the shovel unloads into the firebox from OnShovelUsed (no click), through the same UnloadCoal");

            // The mod: the click holds the aim, the thrust's end hands it over.
            check(Calls(typeof(ShovelRakeCompatiblePatch), "Postfix", typeof(ShovelUseAim), nameof(ShovelUseAim.Click)),
                "a click that starts a throw or rake holds where it points (ShovelRakeCompatiblePatch -> ShovelUseAim.Click)");
            check(Calls(typeof(ShovelUseAim), nameof(ShovelUseAim.Click), typeof(ClickedAim<Sim.DoorAimSample>), nameof(ClickedAim<Sim.DoorAimSample>.Click))
                  && Calls(typeof(ShovelUseAim), nameof(ShovelUseAim.ForUse), typeof(ClickedAim<Sim.DoorAimSample>), nameof(ClickedAim<Sim.DoorAimSample>.TryTake)),
                "ShovelUseAim keeps the click's aim in a ClickedAim and takes it at the thrust's end");
            check(Calls(typeof(ShovelRakePatch), "Prefix", typeof(ShovelUseAim), nameof(ShovelUseAim.ForUse))
                  && Calls(typeof(ShovelRakePatch), "Prefix", typeof(Sim.RealisticFirebox), nameof(Sim.RealisticFirebox.NoteAim))
                  && Calls(typeof(ShovelRakePatch), "Prefix", typeof(Sim.RealisticFirebox), nameof(Sim.RealisticFirebox.Rake)),
                "at the thrust's end a throw notes its click's aim before the coal goes in, and a rake rakes its click's zone");
            check(Calls(typeof(ShovelHoverPatch), "Postfix", typeof(ShovelUseAim), nameof(ShovelUseAim.TryMeasure))
                  && Calls(typeof(ShovelUseAim), nameof(ShovelUseAim.Click), typeof(ShovelUseAim), nameof(ShovelUseAim.TryMeasure)),
                "the hover and the click measure the aim the same way");

            var vrPatch = typeof(VrThrowAimPatch).GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>().FirstOrDefault();
            check(vrPatch != null && vrPatch.info.declaringType == typeof(ShovelNonPhysicalCoal) && vrPatch.info.methodName == "UnloadCoal"
                  && vrPatch.info.argumentTypes != null && vrPatch.info.argumentTypes.SequenceEqual(new[] { typeof(FireboxSimController) })
                  && Calls(typeof(VrThrowAimPatch), "Prefix", typeof(VrShovelRakeController), nameof(VrShovelRakeController.TryAimThrow))
                  && Calls(typeof(VrThrowAimPatch), "Prefix", typeof(VRManager), nameof(VRManager.IsVREnabled)),
                "a VR throw is aimed by the shovel just before its unload into the firebox (VrThrowAimPatch on UnloadCoal(FireboxSimController))");
        }

        private static bool Calls(Type type, string method, Type calleeType, string callee) =>
            type.GetMethods(Declared).Where(m => m.Name == method).Any(m => CallsIn(m, calleeType, callee));

        private static bool CallsIn(MethodBase method, Type calleeType, string callee) =>
            method != null && PatchProcessor.GetOriginalInstructions(method).Any(i => i.operand is MethodBase b && b.DeclaringType == calleeType && b.Name == callee);

        private static bool CallsIn(MethodBase method, MethodBase callee) =>
            method != null && callee != null && PatchProcessor.GetOriginalInstructions(method).Any(i => i.operand is MethodBase b && b == callee);
    }
}
