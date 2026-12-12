using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Stroke-rate pulsation on an open-heater (Worthington SA) feed pump's
    /// cold-pump discharge gauge. The reciprocating hot-water pump draws from
    /// the heater and float-controlled supply line on every stroke, kicking
    /// the cab gauge needle at the pump's stroke cadence
    /// (<see cref="FeedPumpVoice.StrokesPerMinute"/>): slow steady swings when
    /// feeding lightly or choked by the drifting valve, brisk rhythmic swings
    /// at full feed, fast erratic flutter when racing on flashing water, and
    /// dead flat when shut or starved of suction.
    /// </summary>
    public sealed class FeedPumpGaugePulse
    {
        /// <summary>Strokes per minute at full capacity, matching <see cref="FeedPumpVoice.StrokesPerMinute"/>.</summary>
        public const float StrokesPerMinute = FeedPumpVoice.StrokesPerMinute;

        /// <summary>Base half-swing (bar) at slow steady pumping so low-rate strokes read clearly on a 5-bar dial.</summary>
        public const float BaseAmplitudeBar = 0.14f;

        /// <summary>Extra half-swing per unit of pump speed during normal feeding.</summary>
        public const float SpeedAmplitudeSlope = 0.16f;

        /// <summary>Maximum half-swing (bar) before gauge damping.</summary>
        public const float MaxAmplitudeBar = 0.40f;

        /// <summary>Bourdon-tube mechanical roll-off frequency, in strokes/s.</summary>
        public const float DampingCutoffHz = 5.5f;

        private const float AmplitudeSmoothTime = 0.08f;

        private double strokes;
        private float currentAmplitude;

        /// <summary>Current stroke phase (0 to 1).</summary>
        public double Phase => strokes;

        /// <summary>Smoothed current half-amplitude in bar (0 when off or suction is lost).</summary>
        public float Amplitude => currentAmplitude;

        /// <summary>
        /// Advances the pulse model by <paramref name="dt"/> seconds and returns
        /// the instantaneous Worthington cold-pump gauge reading in bar.
        /// </summary>
        public float Sample(float dt, float meanGaugeBar, float speed, FeedPumpState state)
        {
            var mean = Math.Max(0f, Smoothing.Finite(meanGaugeBar));
            var spd = Math.Max(0f, Math.Min(3f, Smoothing.Finite(speed)));
            var step = dt > 0f && !float.IsInfinity(dt) && !float.IsNaN(dt) ? Math.Min(dt, 0.25f) : 0f;

            var racing = state == FeedPumpState.Racing;
            var pumping = (state == FeedPumpState.Feeding || state == FeedPumpState.Choked || racing)
                          && spd > 0.01f && mean > 0.06f;
            var targetAmp = 0f;
            if (pumping)
            {
                var rateScale = racing ? 1.35f : 1f;
                var strokesPerSec = spd * (StrokesPerMinute / 60f) * rateScale;
                strokes = (strokes + strokesPerSec * step) % 1.0;

                var ramp = Smoothing.Clamp01(spd / 0.08f);
                var raw = (BaseAmplitudeBar + SpeedAmplitudeSlope * Math.Min(spd, 1.5f)) * (racing ? 1.3f : 1f) * ramp;
                var ratio = strokesPerSec / DampingCutoffHz;
                var damping = (float)(1.0 / Math.Sqrt(1.0 + ratio * ratio));
                targetAmp = Math.Min(Math.Min(MaxAmplitudeBar, raw) * damping, mean * 0.85f);
            }

            if (step > 0f)
            {
                var alpha = 1f - (float)Math.Exp(-step / AmplitudeSmoothTime);
                currentAmplitude += (targetAmp - currentAmplitude) * alpha;
                if (currentAmplitude < 1e-4f && targetAmp == 0f)
                    currentAmplitude = 0f;
            }
            else if (!pumping)
            {
                currentAmplitude = 0f;
            }

            if (currentAmplitude <= 0f)
                return mean;

            var angle = 2.0 * Math.PI * strokes;
            // Normal reciprocating stroke: asymmetric hydraulic dip-and-rebound kick.
            // Racing on flashing water: fast erratic vapor-lock flutter.
            var wave = racing
                ? (float)(0.55 * Math.Sin(angle) + 0.30 * Math.Sin(3.7 * angle + 0.9) + 0.15 * Math.Sin(6.3 * angle + 1.7))
                : (float)(0.72 * Math.Sin(angle) - 0.28 * Math.Sin(2.0 * angle));
            return Math.Max(0f, mean + currentAmplitude * wave);
        }

        /// <summary>Resets stroke phase and smoothed amplitude.</summary>
        public void Reset()
        {
            strokes = 0.0;
            currentAmplitude = 0f;
        }
    }
}
