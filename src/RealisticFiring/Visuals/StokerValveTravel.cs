using System;
using System.Collections;
using System.Linq;
using DV.CabControls;
using DV.CabControls.Spec;
using DV.Interaction;
using DV.Simulation.Ports;
using DV.VR;
using DV.VRTK_Extensions;
using HarmonyLib;
using LocoSim.Definitions;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;
using VRTK;
using VRTK.GrabAttachMechanics;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Upgrades cab globe handwheels (stoker engine throttle, stoker master
    /// and distributor jets, feedwater pump, over-fire jets, drifting valve,
    /// blower, oil-burner atomizer/heater, and separate injector water
    /// regulating handwheels) to realistic multi-turn travel (2 to 2.5 full
    /// revolutions = 720°–900°) in 1 % detents with responsive mouse-wheel
    /// scrolling.
    ///
    /// Stock and CCL cab handwheels use a limited Unity <see cref="HingeJoint"/>
    /// clamped to ±177° (less than a single turn) and 11–37 notches. Unlocking
    /// the hinge limits (<c>useLimits = false</c>) and driving multi-turn state
    /// through <see cref="MultiTurnValve"/> lets each physical 3D wheel spin
    /// smoothly through multiple complete 360° revolutions with hard stops at
    /// shut and wide open, crisp 1–2 % mouse-wheel control, natural screen-space
    /// and VR dragging, and zero drift from cab knocks or reloads.
    ///
    /// With the hinge's limits off, nothing physical stops a VR hand, whose grab
    /// spins the rigidbody by its own angular velocity over any spring (#548).
    /// So the hand's twist drives <see cref="MultiTurnValve"/> and the wheel is
    /// posed from it, as a desktop drag is, with a haptic bump at each stop.
    /// </summary>
    internal sealed class StokerValveTravel : MonoBehaviour
    {
        /// <summary>Full revolutions from shut to wide open.</summary>
        internal const float Turns = MultiTurnValve.DefaultTurns;

        /// <summary>Total physical wheel travel, in degrees (720° = two full turns).</summary>
        internal const float TotalDegrees = MultiTurnValve.DefaultTotalDegrees;

        /// <summary>A hundred steps of 1 % across the two full turns (7.2° per step).</summary>
        internal const int Notches = MultiTurnValve.DefaultNotches;

        // Smooth visual catch-up speed for scroll-wheel turns (2 full turns/s).
        private const float ScrollDegreesPerSecond = 720f;
        // Minimum spacing between audible detent clicks during fast spins, in s.
        private const float ClickCooldown = 0.035f;

        private static readonly AccessTools.FieldRef<RotaryBase, bool> IsInitialized =
            AccessTools.FieldRefAccess<RotaryBase, bool>("isInitialized");
        private static readonly AccessTools.FieldRef<RotaryBase, float> DiffThresholdField =
            AccessTools.FieldRefAccess<RotaryBase, float>("diffThreshold");
        private static readonly AccessTools.FieldRef<RotaryBase, HingeJoint> JointField =
            AccessTools.FieldRefAccess<RotaryBase, HingeJoint>("hj");
        private static readonly AccessTools.FieldRef<RotaryBase, HingeJointAngleFix> AngleFixField =
            AccessTools.FieldRefAccess<RotaryBase, HingeJointAngleFix>("hjaf");
        private static readonly AccessTools.FieldRef<RotaryBase, Rigidbody> BodyField =
            AccessTools.FieldRefAccess<RotaryBase, Rigidbody>("rb");
        private static readonly AccessTools.FieldRef<RotaryBase, Quaternion> InitialRotationField =
            AccessTools.FieldRefAccess<RotaryBase, Quaternion>("initialLocalRotation");
        private static readonly AccessTools.FieldRef<GrabHandlerHingeJoint, float> GrabTargetField =
            AccessTools.FieldRefAccess<GrabHandlerHingeJoint, float>("newTargetPosition");
        private static readonly AccessTools.FieldRef<LeverAudio, float> AudioMinAngle =
            AccessTools.FieldRefAccess<LeverAudio, float>("minAngle");
        private static readonly AccessTools.FieldRef<LeverAudio, float> AudioMaxAngle =
            AccessTools.FieldRefAccess<LeverAudio, float>("maxAngle");
        private static readonly Action<ControlImplBase, float> RequestValueUpdate =
            (Action<ControlImplBase, float>)Delegate.CreateDelegate(
                typeof(Action<ControlImplBase, float>),
                AccessTools.Method(typeof(ControlImplBase), "RequestValueUpdate"));
        private static readonly Func<RotaryBase, IEnumerator> CreateInitializeRoutine =
            (Func<RotaryBase, IEnumerator>)Delegate.CreateDelegate(
                typeof(Func<RotaryBase, IEnumerator>),
                AccessTools.Method(typeof(RotaryBase), "Initialize"));

        private RotaryBase control;
        private MultiTurnValve valve;
        private FineScroll fineScroll;
        private int openSign = 1;
        private AudioClip notchClip;
        private AudioSource clickSource;

        private HingeJoint hj;
        private HingeJointAngleFix hjaf;
        private Rigidbody rb;
        private GrabHandlerHingeJoint grabHandler;
        private Quaternion initialRotation;
        private bool bound;

        private float displayedAngle;
        private bool animatingScroll;
        private bool screenDragging;
        private bool physicalGrabbed;
        private VRTK_InteractableObject interactable;
        private TelegrabbableTwistScroller twistScroller;
        private Transform hand;
        private Quaternion lastHandRotation;
        private bool atStop;
        private float lastPhysicalAngle;
        private bool kinematicTaken;
        private bool wasKinematic;
        private float lastClickAt = float.NegativeInfinity;

        /// <summary>
        /// Whether <paramref name="spec"/> is a stock/CCL limited rotary valve
        /// ready to be upgraded to multi-turn travel (stepped or continuous,
        /// with finite hinge stops and no inner return spring).
        /// </summary>
        internal static bool Fits(Rotary spec) =>
            !(spec is null) && spec.useLimits && !spec.useInnerLimitSpring
            && spec.jointLimitMax - spec.jointLimitMin > 1f
            && (!spec.useSteppedJoint || (spec.notches >= 2 && spec.notches < Notches));

        /// <summary>
        /// Configures <paramref name="spec"/> for unlimited multi-turn rotation
        /// before <see cref="RotaryBase"/> builds its hinge joint.
        /// </summary>
        internal static void Regear(Rotary spec)
        {
            spec.useLimits = false;
            spec.useSteppedJoint = false;
            spec.notches = Notches;
            spec.jointLimitMin = 0f;
            spec.jointLimitMax = 0f;
            spec.jointStartingPos = 0f;
        }

        /// <summary>
        /// Returns the realistic full-turn travel for <paramref name="portId"/> on
        /// <paramref name="car"/> if it is a steam globe valve on a locomotive the
        /// mod manages, or 0 for switches, levers, and stock/excluded engines.
        /// </summary>
        internal static float TurnsForPort(TrainCar car, string portId)
        {
            if (car == null || string.IsNullOrEmpty(portId) || LeftStock.Is(car))
                return 0f;
            var sim = car.SimController;
            var flow = sim != null ? sim.SimulationFlow : null;
            if (flow == null)
                return 0f;

            // Stoker engine throttle (CCL native or S282 upgraded).
            if (flow.OrderedSimComps.OfType<RealisticStoker>().Any(s => s.ThrottlePort != null && s.ThrottlePort.id == portId))
                return MultiTurnValve.StokerThrottleTurns;

            // Stoker distributor manifold globe valves.
            if (portId == StokerJetControls.Master.PortId)
                return MultiTurnValve.StokerMasterTurns;
            for (var i = 1; i < StokerJetControls.Valves.Count; i++)
                if (portId == StokerJetControls.Valves[i].PortId)
                    return MultiTurnValve.StokerJetTurns;

            // Mod-added cab steam globe valves.
            if (portId == FeedwaterFit.Valve.PortId)
                return MultiTurnValve.FeedPumpTurns;
            if (portId == RealisticFirebox.JetsControl.PortId)
                return MultiTurnValve.OverFireJetsTurns;
            if (portId == DriftingFittings.ValveControl.PortId)
                return MultiTurnValve.DriftingValveTurns;
            if (portId == OilBurnerFit.Atomizer.PortId || portId == OilBurnerFit.Heater.PortId)
                return MultiTurnValve.OilSteamValveTurns;

            // Separate injector water regulating handwheels.
            if (InjectorRig.TryGet(car, out var injectorRig)
                && injectorRig.Circuits.Any(c => c.WaterValve != null && c.WaterValve.id == portId))
                return MultiTurnValve.InjectorWaterTurns;

            // Cab blower handwheel, only on engines whose fire the mod runs.
            var managed = flow.OrderedSimComps.Any(c => c is RealisticFirebox || c is RealisticOilFirebox);
            if (managed && sim.connectionsDefinition is SimConnectionDefinition graph
                && graph.executionOrder != null && graph.portReferenceConnections != null)
            {
                var exhaust = graph.executionOrder.OfType<SteamExhaustDefinition>().FirstOrDefault();
                if (exhaust != null)
                {
                    var blowerPort = graph.portReferenceConnections
                        .FirstOrDefault(r => r.portReferenceId == $"{exhaust.ID}.BLOWER_CONTROL")?.portId;
                    if (portId == blowerPort)
                        return MultiTurnValve.BlowerTurns;
                }
            }

            return 0f;
        }

        private static float TurnsFor(InteractablePortFeeder feeder) =>
            feeder == null ? 0f : TurnsForPort(TrainCar.Resolve(feeder.gameObject), feeder.portId);

        /// <summary>
        /// Whether a positive scroll/drag input opens (+1) or closes (-1) the
        /// valve, matching stock <see cref="RotaryBase"/>'s scroll direction
        /// for both spring-rotated and torque-rotated handwheels.
        /// </summary>
        internal static int OpenSign(Rotary spec)
        {
            if (spec is null)
                return 1;
            var scrollSign = spec.scrollWheelHoverScroll < 0f ? -1 : 1;
            return spec.scrollWheelUseSpringRotation
                ? scrollSign
                : scrollSign * (spec.invertDirection ? -1 : 1);
        }

        internal static bool IsRotaryInitialized(RotaryBase rotary) =>
            rotary != null && IsInitialized(rotary);

        internal static IEnumerator CreateInitialize(RotaryBase rotary) =>
            CreateInitializeRoutine(rotary);

        internal static void OnWake(RotaryBase rotary)
        {
            if (rotary == null || rotary.GetComponent<StokerValveTravel>() != null
                || rotary.GetComponent<KeepSingleTurn>() != null || !Fits(rotary.Spec))
                return;
            var turns = TurnsFor(rotary.GetComponent<InteractablePortFeeder>());
            if (!(turns > 0f))
                return;
            var sign = OpenSign(rotary.Spec);
            var invert = rotary.Spec.invertDirection;
            if (rotary.GetComponent<S282ContinuousWaterWheel>() is S282ContinuousWaterWheel s282Water && s282Water.InvertSpin)
                invert = !invert;
            var clip = rotary.Spec.notch;
            Regear(rotary.Spec);
            DiffThresholdField(rotary) = float.PositiveInfinity;
            var travel = rotary.gameObject.AddComponent<StokerValveTravel>();
            travel.Setup(rotary, invert, sign, turns * 360f, clip);
        }

        private void Setup(RotaryBase rotary, bool invert, int sign, float totalDegrees, AudioClip clip)
        {
            control = rotary;
            openSign = sign < 0 ? -1 : 1;
            valve = new MultiTurnValve(invert, totalDegrees, Notches);
            fineScroll = new FineScroll();
            notchClip = clip;
        }

        private bool EnsureBound()
        {
            if (bound)
            {
                EnsureGrabHandlerSafe();
                return true;
            }
            if (control == null || !IsInitialized(control))
                return false;
            hj = JointField(control);
            hjaf = AngleFixField(control);
            rb = BodyField(control);
            initialRotation = InitialRotationField(control);
            if (hj == null || rb == null)
                return false;
            hj.useLimits = false;
            hj.useSpring = true;
            DiffThresholdField(control) = float.PositiveInfinity;
            var leverAudio = GetComponent<LeverAudio>();
            if (leverAudio != null)
            {
                // Keep valve turning drag sound without spurious limit clunks at 0° mid-turn.
                AudioMinAngle(leverAudio) = -270f;
                AudioMaxAngle(leverAudio) = 270f;
            }
            valve.SetValue(control.Value);
            displayedAngle = valve.SignedAngle;
            ApplyPoseAndSpring(displayedAngle);
            SetupClickAudio();
            BindVr();
            bound = true;
            EnsureGrabHandlerSafe();
            return true;
        }

        // RotaryVRTK adds these after its base's Awake, where this component is added.
        private void BindVr()
        {
            interactable = GetComponent<VRTK_InteractableObject>();
            var track = GetComponent<VRTK_TrackObjectGrabAttach>();
            if (interactable != null && track != null)
                track.angularVelocityLimit = 0f; // The grab never spins the body, as the game's 0 velocityLimit never moves it.
            // The game set its step before the wheel had 1 % detents: 22.5° each, six turns of the wrist for the travel.
            twistScroller = GetComponent<TelegrabbableTwistScroller>();
            if (twistScroller != null)
                twistScroller.anglePerScroll = MultiTurnValve.TwistDegreesPerStep;
        }

        private void EnsureGrabHandlerSafe()
        {
            if (grabHandler == null)
                grabHandler = GetComponent<GrabHandlerHingeJoint>();
            if (grabHandler != null && grabHandler.resetTargetPositionOnUngrab)
                grabHandler.resetTargetPositionOnUngrab = false;
        }

        private void SetupClickAudio()
        {
            if (notchClip == null || clickSource != null)
                return;
            clickSource = gameObject.AddComponent<AudioSource>();
            clickSource.clip = notchClip;
            clickSource.loop = false;
            clickSource.playOnAwake = false;
            clickSource.spatialBlend = 1f;
            clickSource.rolloffMode = AudioRolloffMode.Linear;
            clickSource.minDistance = 1f;
            clickSource.maxDistance = 12f;
            clickSource.dopplerLevel = 0f;
            clickSource.volume = 0.7f;
            var car = TrainCar.Resolve(gameObject);
            if (car != null && car.interior != null)
            {
                var mixer = car.interior.GetComponentsInChildren<AudioSource>(true)
                    .Select(s => s.outputAudioMixerGroup)
                    .FirstOrDefault(g => g != null);
                if (mixer != null)
                    clickSource.outputAudioMixerGroup = mixer;
            }
        }

        private void PlayClick()
        {
            if (clickSource == null || notchClip == null)
                return;
            if (Time.unscaledTime - lastClickAt < ClickCooldown)
                return;
            lastClickAt = Time.unscaledTime;
            clickSource.PlayOneShot(notchClip, 0.7f);
        }

        internal void OnAcceptSetValue(float newValue)
        {
            if (valve == null || control == null || control.IsGrabbed())
                return;
            valve.SetValue(newValue);
            if (!EnsureBound())
                return;
            if (!animatingScroll)
            {
                displayedAngle = valve.SignedAngle;
                ApplyPoseAndSpring(displayedAngle);
            }
        }

        internal void OnScroll(ScrollAction action)
        {
            if (action == ScrollAction.Release || valve == null || control == null)
                return;
            if (control.IsGrabbed() || !control.InteractionAllowed)
                return;
            var way = (action.IsPositive() ? 1 : -1) * openSign;
            // A twist from a distance is already as fine as the wrist turns it.
            var steps = twistScroller != null && twistScroller.enabled ? way : fineScroll.Take(Time.unscaledTime, way);
            if (steps == 0)
                return;
            if (!valve.StepNotches(steps))
                return;
            RequestValueUpdate(control, valve.Value);
            PlayClick();
            if (EnsureBound())
            {
                EnterKinematic();
                animatingScroll = true;
            }
        }

        internal bool IsAtEnd(ScrollAction action) =>
            valve != null && valve.IsAtEnd((action.IsPositive() ? 1 : -1) * openSign > 0);

        internal void OnDragFeedValue(GrabHandlerHingeJoint handler, float value)
        {
            if (valve == null || control == null || !control.InteractionAllowed)
                return;
            grabHandler = handler;
            handler.resetTargetPositionOnUngrab = false;
            if (!EnsureBound())
                return;
            animatingScroll = false;
            physicalGrabbed = false;
            screenDragging = true;
            EnterKinematic();

            var changed = valve.DragOpening(value * openSign * MultiTurnValve.DragDegreesPerFeedUnit);
            displayedAngle = valve.SignedAngle;
            ApplyPoseAndSpring(displayedAngle);
            GrabTargetField(handler) = valve.WrappedHingeAngle;
            if (changed)
            {
                RequestValueUpdate(control, valve.Value);
                PlayClick();
            }
        }

        private void Update()
        {
            if (!EnsureBound())
                return;

            var grabbed = control.IsGrabbed();
            if (grabbed && !screenDragging && interactable != null)
            {
                var holding = interactable.GetGrabbingObject();
                if (holding != null)
                    TurnByHand(holding.transform);
                return;
            }
            if (grabbed)
            {
                if (animatingScroll)
                {
                    animatingScroll = false;
                    if (!screenDragging)
                        ExitKinematic();
                }
                if (!screenDragging)
                {
                    // World-space drag: unwrap hinge angle across ±180°.
                    if (!physicalGrabbed)
                    {
                        physicalGrabbed = true;
                        lastPhysicalAngle = hjaf != null ? MultiTurnValve.Wrap180(hjaf.Angle) : valve.WrappedHingeAngle;
                    }
                    else if (hjaf != null)
                    {
                        var changed = valve.TrackPhysicalAngle(hjaf.Angle, ref lastPhysicalAngle, out var hitStop);
                        displayedAngle = valve.SignedAngle;
                        if (hitStop)
                        {
                            SetSpringTarget(valve.WrappedHingeAngle);
                            if (grabHandler != null)
                                GrabTargetField(grabHandler) = valve.WrappedHingeAngle;
                        }
                        if (changed)
                        {
                            RequestValueUpdate(control, valve.Value);
                            PlayClick();
                        }
                    }
                }
                return;
            }

            // Just released from a drag or physical grab: snap cleanly onto the detent and hold.
            hand = null;
            if (screenDragging || physicalGrabbed)
            {
                screenDragging = false;
                physicalGrabbed = false;
                valve.SnapToNotch();
                displayedAngle = valve.SignedAngle;
                ExitKinematic();
                ApplyPoseAndSpring(displayedAngle);
                if (grabHandler != null)
                    GrabTargetField(grabHandler) = valve.WrappedHingeAngle;
                RequestValueUpdate(control, valve.Value);
                return;
            }

            // Smoothly spin the wheel through its two-turn arc while scrolling.
            if (animatingScroll)
            {
                var target = valve.SignedAngle;
                displayedAngle = Mathf.MoveTowards(displayedAngle, target, ScrollDegreesPerSecond * Time.deltaTime);
                ApplyPoseAndSpring(displayedAngle);
                if (Mathf.Abs(displayedAngle - target) <= 0.05f)
                {
                    displayedAngle = target;
                    animatingScroll = false;
                    ExitKinematic();
                    ApplyPoseAndSpring(displayedAngle);
                }
            }
        }

        /// <summary>
        /// Turns the wheel with the hand holding it: by the hand's twist about
        /// the wheel's axis since the last frame, in the cab's frame, so the
        /// engine's own turning is not a twist. The first frame of a grip only
        /// takes its bearing.
        /// </summary>
        internal void TurnByHand(Transform holding)
        {
            var parent = transform.parent;
            var rotation = parent != null ? Quaternion.Inverse(parent.rotation) * holding.rotation : holding.rotation;
            animatingScroll = false;
            physicalGrabbed = true;
            EnterKinematic();
            if (hand != holding)
            {
                hand = holding;
                lastHandRotation = rotation;
                atStop = false;
                return;
            }
            var turn = rotation * Quaternion.Inverse(lastHandRotation);
            lastHandRotation = rotation;
            var axis = (initialRotation * hj.axis).normalized;
            var changed = valve.TurnHinge(MultiTurnValve.Twist(turn.x, turn.y, turn.z, turn.w, axis.x, axis.y, axis.z), out var hitStop);
            displayedAngle = valve.SignedAngle;
            ApplyPoseAndSpring(displayedAngle);
            if (hitStop && !atStop)
                PulseHand(holding.gameObject);
            // Felt once a visit: a hand resting on the stop does not buzz.
            atStop = hitStop || atStop && (valve.IsAtEnd(true) || valve.IsAtEnd(false));
            if (changed)
            {
                RequestValueUpdate(control, valve.Value);
                PlayClick();
            }
        }

        private static void PulseHand(GameObject holding)
        {
            var controller = VRTK_ControllerReference.GetControllerReference(holding);
            if (controller != null && controller.IsValid())
                HapticUtils.DoHapticPulse(controller, HapticIntensityType.Normal);
        }

        private void OnDisable()
        {
            hand = null;
            animatingScroll = false;
            screenDragging = false;
            physicalGrabbed = false;
            ExitKinematic();
        }

        private void EnterKinematic()
        {
            if (rb == null || kinematicTaken)
                return;
            wasKinematic = rb.isKinematic;
            rb.isKinematic = true;
            kinematicTaken = true;
        }

        private void ExitKinematic()
        {
            if (rb == null || !kinematicTaken)
                return;
            rb.isKinematic = wasKinematic;
            kinematicTaken = false;
        }

        private void ApplyPoseAndSpring(float signedAngle)
        {
            var wrapped = MultiTurnValve.Wrap180(signedAngle);
            transform.localRotation = initialRotation * Quaternion.AngleAxis(wrapped, hj.axis);
            SetSpringTarget(wrapped);
        }

        private void SetSpringTarget(float wrappedAngle)
        {
            if (hj == null)
                return;
            var spring = hj.spring;
            spring.targetPosition = wrappedAngle;
            hj.spring = spring;
        }
    }

    /// <summary>
    /// Marks a limited-arc rotary handle or in-place lever (such as the LMS
    /// 8F's left-side 150° cab-bounded handle or the LMS 4F's in-place levers)
    /// so <see cref="StokerValveTravel"/> leaves its physical arc intact.
    /// </summary>
    internal sealed class KeepSingleTurn : MonoBehaviour { }

    [HarmonyPatch(typeof(RotaryBase))]
    internal static class StokerValveRotaryPatches
    {
        [HarmonyPatch("Awake")]
        [HarmonyPostfix]
        private static void AfterAwake(RotaryBase __instance)
        {
            try
            {
                StokerValveTravel.OnWake(__instance);
            }
            catch (Exception e)
            {
                Main.Mod?.Logger.LogException("stoker valve travel", e);
            }
        }

        [HarmonyPatch("OnEnable")]
        [HarmonyPrefix]
        private static bool BeforeOnEnable(RotaryBase __instance)
        {
            // CheckValueChange() is a 14-byte private non-virtual iterator factory
            // that Mono JIT can inline directly into RotaryBase.OnEnable(), bypassing
            // BeforeCheckValueChange and resetting unlocked (0..0 limit) valves to 0
            // every 20 ms while turning. Intercepting virtual OnEnable() guarantees
            // CheckValueChange() is never started on multi-turn valves.
            if (__instance.GetComponent<StokerValveTravel>() == null)
            {
                try { StokerValveTravel.OnWake(__instance); }
                catch (Exception e) { Main.Mod?.Logger.LogException("stoker valve travel", e); }
            }
            if (__instance.GetComponent<StokerValveTravel>() == null)
                return true;
            if (!StokerValveTravel.IsRotaryInitialized(__instance))
                __instance.StartCoroutine(StokerValveTravel.CreateInitialize(__instance));
            return false;
        }

        [HarmonyPatch("CheckValueChange")]
        [HarmonyPrefix]
        private static bool BeforeCheckValueChange(RotaryBase __instance, ref IEnumerator __result)
        {
            if (__instance.GetComponent<StokerValveTravel>() == null)
                return true;
            __result = Empty();
            return false;
        }

        [HarmonyPatch("AcceptSetValue")]
        [HarmonyPrefix]
        private static bool BeforeAcceptSetValue(RotaryBase __instance, float newValue)
        {
            var travel = __instance.GetComponent<StokerValveTravel>();
            if (travel == null)
                return true;
            travel.OnAcceptSetValue(newValue);
            return false;
        }

        [HarmonyPatch(nameof(RotaryBase.Scroll))]
        [HarmonyPrefix]
        private static bool BeforeScroll(RotaryBase __instance, ScrollAction action)
        {
            var travel = __instance.GetComponent<StokerValveTravel>();
            if (travel == null)
                return true;
            travel.OnScroll(action);
            return false;
        }

        [HarmonyPatch(nameof(RotaryBase.IsAtEnd))]
        [HarmonyPrefix]
        private static bool BeforeIsAtEnd(RotaryBase __instance, ScrollAction action, ref bool __result)
        {
            var travel = __instance.GetComponent<StokerValveTravel>();
            if (travel == null)
                return true;
            __result = travel.IsAtEnd(action);
            return false;
        }

        private static IEnumerator Empty()
        {
            yield break;
        }
    }

    [HarmonyPatch(typeof(GrabHandlerHingeJoint), nameof(GrabHandlerHingeJoint.FeedValue))]
    internal static class StokerValveDragPatch
    {
        private static bool Prefix(GrabHandlerHingeJoint __instance, float value)
        {
            var travel = __instance.GetComponent<StokerValveTravel>();
            if (travel == null)
                return true;
            travel.OnDragFeedValue(__instance, value);
            return false;
        }
    }
}
