using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
            cylinders.Leak(turns, chest, temperature);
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
            var cylinders = EngineCylinders.Of(__instance);
            var mean = cylinders.Model.Cycle(admissionPressure, cylinders.Leaks.Leak).MeanEffectivePressure;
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
            var cylinders = EngineCylinders.Of(___sim);
            var cycle = cylinders.Model.Cycle(Mathf.Abs(___admissionPressure), cylinders.Leaks.Leak);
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
        // On a game following the loco too (Net.Follows): the steam path shows
        // the simulating game's mirrored state from BeginTick, the superheater
        // is stepped as this game's own estimate for its overlay, and the
        // cylinders are worked out from the simulating game's ports; none
        // writes a port that game sends.
        private static void Prefix(ReciprocatingSteamEngine __instance, float delta) => Run(__instance, delta);

        /// <summary>The steam path, superheater and followed cylinders a tick; also for a followed loco whose sim is off (<see cref="FollowerTick"/>).</summary>
        internal static void Run(ReciprocatingSteamEngine engine, float delta)
        {
            EngineSteamPath.BeginTick(engine, delta);
            if (!EngineCylinders.Works(engine))
                return;
            if (EngineSuperheater.TryGet(engine, out var superheater))
                superheater.Step(engine, delta);
            if (Net.Follows(SimCars.Of(engine)))
                EngineCylinders.Of(engine).FollowHost();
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
        // Before the tick, on the host: the game's water-damage meter, so the rings' wear sees what priming adds.
        private static void Prefix(ReciprocatingSteamEngine __instance)
        {
            if (!Net.Follows(SimCars.Of(__instance)) && EngineCylinders.Leaky(__instance))
                EngineBlow.Of(__instance).BeforeTick(__instance);
        }

        private static void Postfix(ReciprocatingSteamEngine __instance, float ___admissionPressure)
        {
            // A guest's engine does not tick (the Multiplayer mod's prefix
            // skips it), but a postfix still runs: from the admission
            // pressure of an engine that never ran, it wrote over the host's
            // exhaust pressure each tick (audit 2026-11-09).
            if (Net.Follows(SimCars.Of(__instance)))
                return;
            if (!EngineCylinders.Works(__instance) || !EngineCylinders.TryGet(__instance, out var cylinders))
                return;
            // The pressure acting on the pistons, after a crack's leak as the stock works it out (and its flat
            // cylinder-cock loss, on an engine whose leaks are not worked out here); the cocks' and the rings' leaks
            // are the diagram's own.
            var leaky = EngineCylinders.Leaky(__instance);
            var leaking = (leaky ? 0f : Mathf.Lerp(0f, 0.1f, __instance.cylinderCockControl.Value))
                          + (__instance.isCylinderCrackedReadOut.Value > 0f ? 0.5f : 0f);
            cylinders.Chest = Mathf.Max(1f, ___admissionPressure - leaking * Mathf.Max(0f, ___admissionPressure - 1f));
            // The beat's, from a chest of at least SteamCylinders.BeatChestCylinders cylinders (#175): the chuffs',
            // with the same deductions; the cocks' and the rings' leaks reach the beat through the synth's own diagram.
            var beat = Mathf.Max(___admissionPressure, cylinders.BeatAdmission);
            cylinders.BeatChest = Mathf.Max(1f, beat - leaking * Mathf.Max(0f, beat - 1f));
            var cycle = cylinders.Model.Cycle(cylinders.Chest, cylinders.Leaks.Leak);
            cylinders.Cycle = cycle;
            cylinders.Settle(__instance.crankRpm.Value / 60f);
            __instance.exhaustPressureReadOut.Value = cycle.ReleasePressure;
            if (leaky)
                EngineBlow.Of(__instance).AfterTick(__instance);
        }
    }

    /// <summary>
    /// The stock tick's flat cylinder-cock loss, a tenth of the gauge pressure off the pistons at any speed, taken
    /// out where the leaks are worked out (<see cref="EngineCylinders.Leaky"/>): the open cocks' leak through the
    /// stroke is the diagram's (<see cref="Core.CylinderLeaks"/>). A crack's loss stays the stock's.
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), nameof(ReciprocatingSteamEngine.Tick))]
    internal static class CylinderCockLeakPatch
    {
        private static readonly MethodInfo Lerp = AccessTools.Method(typeof(Mathf), nameof(Mathf.Lerp), new[] { typeof(float), typeof(float), typeof(float) });
        private static readonly MethodInfo Flat = AccessTools.Method(typeof(CylinderCockLeakPatch), nameof(FlatLoss));

        /// <summary>
        /// Whether the stock's flat loss is out of the engine's tick as it is patched now (another mod's patch of it
        /// has Harmony build it again): only then are the leaks worked out, or the cocks would be counted twice (#450).
        /// </summary>
        internal static bool TakenOut { get; private set; }

        /// <summary>The share of the gauge pressure the cocks take off the pistons: the stock's, or none where the diagram has it.</summary>
        internal static float FlatLoss(float from, float to, float cocks, ReciprocatingSteamEngine engine) =>
            EngineCylinders.Leaky(engine) ? 0f : Mathf.Lerp(from, to, cocks);

        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            TakenOut = false;
            var code = new List<CodeInstruction>(instructions);
            var found = -1;
            for (var i = 2; i < code.Count; i++)
            {
                if (!code[i].Calls(Lerp) || !code[i - 2].LoadsConstant(0.1f))
                    continue;
                if (found >= 0)
                {
                    found = -2;
                    break;
                }
                found = i;
            }
            if (found < 0)
            {
                Main.Mod?.Logger.Warning("the engine's tick has no single cylinder-cock loss: the cocks keep the stock's flat loss");
                return code;
            }
            code[found] = new CodeInstruction(OpCodes.Call, Flat).MoveLabelsFrom(code[found]);
            code.Insert(found, new CodeInstruction(OpCodes.Ldarg_0));
            TakenOut = true;
            return code;
        }
    }

    /// <summary>
    /// The steam the leaks take, where they are worked out (<see cref="EngineCylinders.Leaky"/>): the open cocks'
    /// and the blow's draw on the chest while the valves admit, and what reaches the blast pipe (and so the draft
    /// and the plume) of each stroke's steam: what is left at release, the blow after cut-off, and the blow while
    /// admitting; what went out the cocks does not.
    /// </summary>
    [HarmonyPatch(typeof(ReciprocatingSteamEngine), "SimulateSteamConsumption")]
    internal static class CylinderLeakSteamPatch
    {
        private static void Postfix(ReciprocatingSteamEngine __instance, bool steamInjectedToAnyCylinder, ref float __result)
        {
            if (Net.Follows(SimCars.Of(__instance)) || !EngineCylinders.Leaky(__instance) || !EngineCylinders.TryGet(__instance, out var cylinders))
                return;
            var leaks = cylinders.Leaks;
            if (leaks.Leak <= 0f && leaks.CockRate <= 0f && leaks.BlowRate <= 0f)
                return;
            var retained = cylinders.Model.Cycle(1f, leaks.Leak).Retained;
            var admitting = steamInjectedToAnyCylinder ? 1f : 0f;
            __result += admitting * (leaks.CockRate + leaks.BlowRate);
            var exhaust = __instance.exhaustFlowReadOut.Value;
            __instance.exhaustFlowReadOut.Value = exhaust * (retained + (1f - retained) * leaks.BlowShare) + admitting * leaks.BlowRate;
        }
    }
}
