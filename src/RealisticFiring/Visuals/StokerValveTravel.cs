using System.Linq;
using DV.CabControls;
using DV.CabControls.Spec;
using DV.Simulation.Ports;
using HarmonyLib;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal sealed class StokerValveTravel : MonoBehaviour
    {
        /// <summary>
        /// Degrees either side of the hinge's middle. The game clamps a hinge
        /// at 177, and reads an angle past 180 as the other end: from 177,
        /// three degrees of overshoot would read shut as wide open.
        /// </summary>
        internal const float HalfTurn = 165f;

        /// <summary>A hundred steps of a hundredth.</summary>
        internal const int Notches = 101;

        // Left to settle this long when let go, in s.
        private const float Settle = 0.5f;

        private RotaryBase control;
        private Patches.NotchScroll gate;
        private SteppedJoint stepped;
        private float holdAt;

        /// <summary>Whether <paramref name="spec"/> is a valve to regear: a limited, stepped wheel turning less, in fewer steps.</summary>
        internal static bool Fits(Rotary spec) =>
            !(spec is null) && spec.useLimits && spec.useSteppedJoint && !spec.useInnerLimitSpring
            && spec.notches >= 2 && spec.notches < Notches
            && spec.jointLimitMax - spec.jointLimitMin > 1f && spec.jointLimitMax - spec.jointLimitMin < 2f * HalfTurn;

        /// <summary>The wheel's travel and steps, before its control builds its joint.</summary>
        internal static void Regear(Rotary spec)
        {
            spec.notches = Notches;
            spec.jointLimitMin = -HalfTurn;
            spec.jointLimitMax = HalfTurn;
            spec.jointStartingPos = spec.invertDirection ? HalfTurn : -HalfTurn;
        }

        /// <summary>Whether <paramref name="feeder"/> works the throttle of a stoker engine the mod runs.</summary>
        private static bool WorksStoker(InteractablePortFeeder feeder)
        {
            if (feeder == null || string.IsNullOrEmpty(feeder.portId))
                return false;
            var car = TrainCar.Resolve(feeder.gameObject);
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            return flow != null && flow.OrderedSimComps.OfType<RealisticStoker>().Any(s => s.ThrottlePort != null && s.ThrottlePort.id == feeder.portId);
        }

        internal static void OnWake(RotaryBase rotary)
        {
            if (rotary == null || rotary.GetComponent<StokerValveTravel>() != null || !Fits(rotary.Spec) || !WorksStoker(rotary.GetComponent<InteractablePortFeeder>()))
                return;
            Regear(rotary.Spec);
            var gate = rotary.GetComponent<Patches.NotchScroll>();
            if (gate == null)
                gate = rotary.gameObject.AddComponent<Patches.NotchScroll>();
            gate.Fine = new Core.FineScroll();
            // As much drag shut to full as a handwheel's few turns (#191).
            var feel = rotary.GetComponent<Patches.LeverFeel>() ?? rotary.gameObject.AddComponent<Patches.LeverFeel>();
            feel.Sensitivity = () => Core.StokerValveFeel.Sensitivity();
            feel.InWorld = false;
            rotary.gameObject.AddComponent<StokerValveTravel>();
        }

        private void Update()
        {
            if (stepped == null)
                return;
            if (control.IsGrabbed() || gate.Turning)
            {
                stepped.enabled = true;
                holdAt = Time.time + Settle;
            }
            else if (stepped.enabled && Time.time >= holdAt)
                Hold();
        }

        // The wheel to its value, and no step read from it.
        private void Hold()
        {
            stepped.enabled = false;
            control.SetValue(control.Value);
        }

        /// <summary>The joint's notches and their angle; its Start allows no more than 50.</summary>
        internal static void OnJointStart(SteppedJoint joint)
        {
            var travel = joint.GetComponent<StokerValveTravel>();
            if (travel == null)
                return;
            joint.notches = Notches;
            Traverse.Create(joint).Property("SingleNotchAngle").SetValue(2f * HalfTurn / (Notches - 1));
            travel.control = joint.GetComponent<RotaryBase>();
            travel.gate = joint.GetComponent<Patches.NotchScroll>();
            travel.stepped = joint;
            travel.Hold();
        }
    }

    [HarmonyPatch(typeof(RotaryBase), "Awake")]
    internal static class StokerValveWakePatch
    {
        private static void Postfix(RotaryBase __instance)
        {
            try
            {
                StokerValveTravel.OnWake(__instance);
            }
            catch (System.Exception e)
            {
                Main.Mod?.Logger.LogException("stoker valve travel", e);
            }
        }
    }

    [HarmonyPatch(typeof(SteppedJoint), "Start")]
    internal static class StokerValveJointPatch
    {
        private static void Postfix(SteppedJoint __instance) => StokerValveTravel.OnJointStart(__instance);
    }
}
