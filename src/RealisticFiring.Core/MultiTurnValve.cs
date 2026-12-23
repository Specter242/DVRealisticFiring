using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Multi-turn rotary valve state for a cab handwheel whose hinge joint runs
    /// unlimited (<c>useLimits = false</c>) so it can physically turn past the
    /// ±177° single-turn Unity hinge cap. Tracks unwrapped travel from 0°
    /// (shut) to <see cref="TotalDegrees"/> (wide open, default two full turns =
    /// 720°), with crisp 1 % detents (7.2° per step), hard stops at both ends,
    /// and seamless ±180° wrapping for Unity's HingeJoint spring.
    /// </summary>
    public sealed class MultiTurnValve
    {
        /// <summary>Full revolutions from shut to wide open (default two full turns).</summary>
        public const float DefaultTurns = 2f;

        /// <summary>Realistic full-turn travel for each cab globe valve class (shut to wide open).</summary>
        public const float StokerThrottleTurns = 2f;
        public const float StokerMasterTurns = 2.5f;
        public const float StokerJetTurns = 2f;
        public const float FeedPumpTurns = 2f;
        public const float OverFireJetsTurns = 2f;
        public const float DriftingValveTurns = 2f;
        public const float BlowerTurns = 2.5f;
        public const float OilSteamValveTurns = 2f;
        public const float InjectorWaterTurns = 2f;

        /// <summary>Total rotation from shut to wide open, in degrees (720° = two full turns).</summary>
        public const float DefaultTotalDegrees = DefaultTurns * 360f;

        /// <summary>Detents from shut to wide open (101 = 100 steps of 1 %).</summary>
        public const int DefaultNotches = 101;

        /// <summary>
        /// Degrees of opening per unit passed to <c>GrabHandlerHingeJoint.FeedValue</c>
        /// (which the game feeds as <c>mouseAxisY * 1.8</c>). At 3.6° per feed
        /// unit, 1 mouse unit turns 6.48° (~111 mouse units for the full two
        /// turns—about 2.2× a stock single-turn lever).
        /// </summary>
        public const float DragDegreesPerFeedUnit = 3.6f;

        /// <summary>
        /// Degrees of wrist for each 1 % step when a VR hand twists a wheel
        /// from a distance: one turn of the wrist, in as many grips as it
        /// takes, from shut to open.
        /// </summary>
        public const float TwistDegreesPerStep = 3.6f;

        private readonly bool invertDirection;
        private readonly float totalDegrees;
        private readonly int notches;
        private readonly float stepDegrees;
        private float unwrapped;
        private int notch;

        public MultiTurnValve(bool invertDirection = false, float totalDegrees = DefaultTotalDegrees, int notches = DefaultNotches)
        {
            if (!(totalDegrees > 0f) || float.IsNaN(totalDegrees) || float.IsInfinity(totalDegrees))
                throw new ArgumentOutOfRangeException(nameof(totalDegrees));
            if (notches < 2)
                throw new ArgumentOutOfRangeException(nameof(notches));
            this.invertDirection = invertDirection;
            this.totalDegrees = totalDegrees;
            this.notches = notches;
            stepDegrees = totalDegrees / (notches - 1);
        }

        public bool InvertDirection => invertDirection;
        public float TotalDegrees => totalDegrees;
        public int Notches => notches;
        public float StepDegrees => stepDegrees;

        /// <summary>Unwrapped opening angle from shut (0) to full open (<see cref="TotalDegrees"/>).</summary>
        public float UnwrappedDegrees => unwrapped;

        /// <summary>Signed continuous rotation angle around the hinge axis (negated when inverted).</summary>
        public float SignedAngle => invertDirection ? -unwrapped : unwrapped;

        /// <summary>Equivalent hinge target wrapped into [-180°, +180°].</summary>
        public float WrappedHingeAngle => Wrap180(SignedAngle);

        /// <summary>Current detent index (0 to <see cref="Notches"/> - 1).</summary>
        public int Notch => notch;

        /// <summary>Quantized valve opening (0 to 1, in 1/(Notches-1) steps).</summary>
        public float Value => notch / (float)(notches - 1);

        /// <summary>Sets the valve to a normalized opening (0 to 1), e.g. from save, auto fireman, or multiplayer.</summary>
        public bool SetValue(float value)
        {
            var clamped = Smoothing.Clamp01(Smoothing.Finite(value));
            var oldNotch = notch;
            unwrapped = clamped * totalDegrees;
            notch = Quantize(unwrapped);
            return notch != oldNotch;
        }

        /// <summary>Moves the valve by <paramref name="signedSteps"/> detents (scroll wheel or keyboard). Returns true if the detent changed.</summary>
        public bool StepNotches(int signedSteps)
        {
            if (signedSteps == 0)
                return false;
            var next = Math.Max(0, Math.Min(notches - 1, notch + signedSteps));
            var changed = next != notch;
            notch = next;
            unwrapped = notch * stepDegrees;
            return changed;
        }

        /// <summary>
        /// Advances the valve in the opening direction by <paramref name="openingDegrees"/>
        /// (positive opens, negative closes), clamped cleanly at the 0° and
        /// <see cref="TotalDegrees"/> stops. Returns true if the detent changed.
        /// </summary>
        public bool DragOpening(float openingDegrees)
        {
            var delta = Smoothing.Finite(openingDegrees);
            if (delta == 0f)
                return false;
            var oldNotch = notch;
            unwrapped = Math.Max(0f, Math.Min(totalDegrees, unwrapped + delta));
            notch = Quantize(unwrapped);
            return notch != oldNotch;
        }

        /// <summary>
        /// Tracks a physical hinge rotation (VR hand or world-space grab) by
        /// unwrapping <paramref name="currentHingeAngle"/> against <paramref name="lastHingeAngle"/>
        /// across ±180° seams. Returns true if the detent changed and sets
        /// <paramref name="hitStop"/> when the physical wheel tried to pass an end stop.
        /// </summary>
        public bool TrackPhysicalAngle(float currentHingeAngle, ref float lastHingeAngle, out bool hitStop)
        {
            var current = Wrap180(Smoothing.Finite(currentHingeAngle));
            var deltaHinge = DeltaAngle(lastHingeAngle, current);
            lastHingeAngle = current;
            return TurnHinge(deltaHinge, out hitStop);
        }

        /// <summary>
        /// Turns the wheel by <paramref name="hingeDegrees"/> about its hinge
        /// axis (a VR hand's twist), held at the end stops. Returns true if the
        /// detent changed and sets <paramref name="hitStop"/> when the turn went
        /// on past a stop; what went past is dropped, so turning back moves the
        /// wheel at once.
        /// </summary>
        public bool TurnHinge(float hingeDegrees, out bool hitStop)
        {
            var deltaHinge = Smoothing.Finite(hingeDegrees);
            var deltaOpening = invertDirection ? -deltaHinge : deltaHinge;
            var raw = unwrapped + deltaOpening;
            hitStop = raw < 0f || raw > totalDegrees;
            var oldNotch = notch;
            unwrapped = Math.Max(0f, Math.Min(totalDegrees, raw));
            notch = Quantize(unwrapped);
            return notch != oldNotch;
        }

        /// <summary>Snaps unwrapped rotation cleanly onto the current detent after release.</summary>
        public void SnapToNotch()
        {
            unwrapped = notch * stepDegrees;
        }

        /// <summary>True when a scroll in <paramref name="positive"/> direction cannot advance further.</summary>
        public bool IsAtEnd(bool positive) => positive ? notch >= notches - 1 : notch <= 0;

        /// <summary>Wraps any angle in degrees into (-180°, +180°].</summary>
        public static float Wrap180(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees))
                return 0f;
            var wrapped = (degrees + 180f) % 360f;
            if (wrapped < 0f)
                wrapped += 360f;
            wrapped -= 180f;
            return wrapped <= -180f ? 180f : wrapped;
        }

        /// <summary>Shortest signed angular difference from <paramref name="from"/> to <paramref name="to"/> in (-180°, +180°].</summary>
        public static float DeltaAngle(float from, float to) => Wrap180(to - from);

        /// <summary>
        /// The turn, in degrees in (-180°, +180°], that the rotation
        /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>,
        /// <paramref name="w"/>) makes about a unit axis; its tilt off the axis
        /// is left out.
        /// </summary>
        public static float Twist(float x, float y, float z, float w, float axisX, float axisY, float axisZ)
        {
            var along = x * axisX + y * axisY + z * axisZ;
            return along == 0f && w == 0f ? 0f : Wrap180((float)(2.0 * Math.Atan2(along, w) * 180.0 / Math.PI));
        }

        private int Quantize(float degrees) =>
            Math.Max(0, Math.Min(notches - 1, (int)Math.Round(degrees / stepDegrees)));
    }
}
