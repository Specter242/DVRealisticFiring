using System;
using System.Reflection;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Patches
{
    /// <summary>
    /// The stock engine's steam admission, from the realistic cylinders: the
    /// valve's events in the reverser's notch, the clearance and cushion, and
    /// the port's opening over the admission's real crank angle (the stock
    /// takes the cut-off's share of the stroke's time).
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), "SimulateValveFlow")]
    internal static class CylinderAdmissionPatch
    {
        private static bool Prefix(ReciprocatingSteamEngine __instance, float ___cutoff, float ___steamChestSteamMass, float ___cylinderVolume,
            ref float ___steamMassPerChuff, ref float ___admissionPressure)
        {
            if (!EngineCylinders.Works(__instance))
                return true;
            var cylinders = EngineCylinders.Of(__instance);
            var model = cylinders.Model;
            var intake = __instance.intakePressure.Value;
            var stored = EngineSteamPath.TryGet(__instance, out var path) && path.Active;
            var temperature = cylinders.SteamTemperature(stored && ___steamChestSteamMass > 0 ? path : null);
            model.Set(___cutoff, __instance.exhaustFlowReadOut.Value, intake, temperature);
            var turns = Mathf.Abs(__instance.crankRpm.Value) / 60f;
            var chest = __instance.steamChestPressureReadOut.Value;
            if (___cutoff == 0f || turns == 0f)
            {
                ___admissionPressure = chest;
                cylinders.BeatAdmission = chest;
                return false;
            }
            var available = stored ? path.AdmissionMass : ___steamChestSteamMass;
            var admission = model.Admit(chest, available, __instance.steamChestVolume, ___cylinderVolume, turns,
                EngineCylinders.SteamVolume, EngineCylinders.SteamPressure);
            // An engine whose boiler was balanced for the stock engine takes its steam.
            ___steamMassPerChuff = EngineCylinders.TakesStockSteam(__instance)
                ? Core.SteamCylinders.StockAdmission(___cutoff, ___steamChestSteamMass, __instance.steamChestVolume, ___cylinderVolume)
                : admission.Mass;
            ___admissionPressure = admission.Pressure;
            cylinders.BeatAdmission = cylinders.BeatAdmissionFor(model, admission.Pressure, chest, ___cylinderVolume, turns);
            cylinders.Admitted = admission.Mass;
            cylinders.Condensed = admission.Condensed;
            return false;
        }
    }

    /// <summary>
    /// The engine's torque at speed from the indicator diagram's mean
    /// effective pressure: expansion to release, the toe, the back pressure,
    /// and the cushion's compression (the stock takes a hyperbola against
    /// one bar). Like the stock, the cylinders never drive against the gear.
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), "SimulateMeanTorque")]
    internal static class CylinderMeanTorquePatch
    {
        private static bool Prefix(ReciprocatingSteamEngine __instance, float admissionPressure, float ___pistonArea, ref float __result)
        {
            if (!EngineCylinders.Works(__instance))
                return true;
            var mean = EngineCylinders.Of(__instance).Model.Cycle(admissionPressure).MeanEffectivePressure;
            __result = Mathf.Max(0f, mean) * 100000f * ___pistonArea * (2f / (float)Math.PI) * __instance.pistonStroke / 2f
                       * __instance.numCylinders * Mathf.Sign(__instance.reverserControl.Value);
            return false;
        }
    }

    /// <summary>
    /// Each piston's force at low speed from the same diagram: the working
    /// face's pressure at the piston's place against the other face's
    /// exhaust and cushion (the stock takes one bar).
    /// </summary>
    [HarmonyPatch]
    internal static class CylinderPistonForcePatch
    {
        private static readonly AccessTools.FieldRef<ReciprocatingSteamEngine, float> PistonArea =
            AccessTools.FieldRefAccess<ReciprocatingSteamEngine, float>("pistonArea");

        private static MethodBase TargetMethod() =>
            AccessTools.Method(AccessTools.Inner(typeof(ReciprocatingSteamEngine), "CylinderData"), "CalculatePistonForce");

        private static bool Prefix(ReciprocatingSteamEngine ___sim, float ___admissionPressure, float ___positionWithinStroke, ref float __result)
        {
            if (!EngineCylinders.Works(___sim))
                return true;
            var cycle = EngineCylinders.Of(___sim).Model.Cycle(Mathf.Abs(___admissionPressure));
            var s = Mathf.Clamp01(___positionWithinStroke);
            var net = cycle.Working(s) - cycle.Returning(1f - s);
            __result = Mathf.Sign(___admissionPressure) * Mathf.Max(0f, net) * 100000f * PistonArea(___sim);
            return false;
        }
    }

    /// <summary>
    /// The superheater's elements, a tick at a time, before the engine
    /// admits steam: they read the fire and last tick's steam.
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), nameof(ReciprocatingSteamEngine.Tick))]
    internal static class SuperheaterTickPatch
    {
        // On a guest too (Net.IsClient): the steam path shows the host's
        // mirrored state from BeginTick, the superheater is stepped as the
        // guest's own estimate for its overlay, and the cylinders are worked
        // out from the host's ports; none writes a port the host sends.
        private static void Prefix(ReciprocatingSteamEngine __instance, float delta)
        {
            EngineSteamPath.BeginTick(__instance, delta);
            if (!EngineCylinders.Works(__instance))
                return;
            if (EngineSuperheater.TryGet(__instance, out var superheater))
                superheater.Step(__instance, delta);
            if (Net.IsClient)
                EngineCylinders.Of(__instance).FollowHost();
        }
    }

    /// <summary>
    /// The exhaust pressure each beat carries: the cylinder's pressure at
    /// release (the stock takes the cut-off times the admission pressure).
    /// The chuffs' sound and the smoke read it.
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), nameof(ReciprocatingSteamEngine.Tick))]
    internal static class CylinderExhaustPatch
    {
        private static void Postfix(ReciprocatingSteamEngine __instance, float ___admissionPressure)
        {
            // A guest's engine does not tick (the Multiplayer mod's prefix
            // skips it), but a postfix still runs: from the admission
            // pressure of an engine that never ran, it wrote over the host's
            // exhaust pressure each tick (audit 2026-11-09).
            if (Net.IsClient)
                return;
            if (!EngineCylinders.Works(__instance) || !EngineCylinders.TryGet(__instance, out var cylinders))
                return;
            // The pressure acting on the pistons, after the cocks' and a crack's leaks, as the stock works it out.
            var leaking = Mathf.Lerp(0f, 0.1f, __instance.cylinderCockControl.Value)
                          + (__instance.isCylinderCrackedReadOut.Value > 0f ? 0.5f : 0f);
            cylinders.Chest = Mathf.Max(1f, ___admissionPressure - leaking * Mathf.Max(0f, ___admissionPressure - 1f));
            // The beat's, from a chest of at least SteamCylinders.BeatChestCylinders cylinders (#175): the chuffs'.
            var beat = Mathf.Max(___admissionPressure, cylinders.BeatAdmission);
            cylinders.BeatChest = Mathf.Max(1f, beat - leaking * Mathf.Max(0f, beat - 1f));
            var cycle = cylinders.Model.Cycle(cylinders.Chest);
            cylinders.Cycle = cycle;
            __instance.exhaustPressureReadOut.Value = cycle.ReleasePressure;
        }
    }
}
