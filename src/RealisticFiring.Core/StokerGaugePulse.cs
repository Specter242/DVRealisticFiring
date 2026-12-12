using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Stroke-rate pulsation on a Standard-type stoker engine pressure gauge.
    /// Real firemen read screw cadence directly from the rhythmic kick of the
    /// stoker gauge needle (four steam admissions per revolution on a
    /// two-cylinder double-acting engine): a slow steady tick means a light
    /// feed, a rapid flutter means a heavy feed, deeper swings mean hard
    /// crushing load, and a dead-still pegged needle means a stall or jam.
    /// </summary>
    public sealed class StokerGaugePulse
    {
        /// <summary>Steam admissions per engine revolution.</summary>
        public const int BeatsPerRevolution = StokerVoice.BeatsPerRevolution;

        /// <summary>Minimum visible half-swing (bar) at slow steady cruise so low feeds read clearly on a 7-bar dial.</summary>
        public const float BaseAmplitudeBar = 0.14f;

        /// <summary>Extra half-swing per bar of mean engine pressure.</summary>
        public const float PressureSlope = 0.085f;

        /// <summary>Upper bound on half-swing (bar) before gauge damping.</summary>
        public const float MaxAmplitudeBar = 0.45f;

        /// <summary>Bourdon-tube mechanical roll-off frequency, in beats/s.</summary>
        public const float DampingCutoffHz = 6.5f;

        private const float AmplitudeSmoothTime = 0.08f;

        private double revolutions;
        private float currentAmplitude;

        /// <summary>Current engine crank phase in revolutions (0 to 1).</summary>
        public double Phase => revolutions;

        /// <summary>Smoothed current half-amplitude in bar (0 when stopped or jammed).</summary>
        public float Amplitude => currentAmplitude;

        /// <summary>
        /// Advances the pulse model by <paramref name="dt"/> seconds and returns
        /// the instantaneous gauge needle pressure in bar.
        /// </summary>
        public float Sample(
            float dt,
            float meanPressureBar,
            float speed,
            float revolutionsPerSecond = 1.5f,
            float workingPressureBar = 2.5f,
            bool jammed = false)
        {
            var mean = Math.Max(0f, Smoothing.Finite(meanPressureBar));
            var spd = Smoothing.Clamp01(Smoothing.Finite(speed));
            var rps = Math.Max(0.1f, Math.Min(6f, Smoothing.Finite(revolutionsPerSecond, 1.5f)));
            var wp = Math.Max(0.2f, Smoothing.Finite(workingPressureBar, 2.5f));
            var step = dt > 0f && !float.IsInfinity(dt) && !float.IsNaN(dt) ? Math.Min(dt, 0.25f) : 0f;

            var turning = !jammed && spd > 0.005f && mean > 0.02f;
            var targetAmp = 0f;
            if (turning)
            {
                var beatsPerSec = spd * rps * BeatsPerRevolution;
                revolutions = (revolutions + spd * rps * step) % 1.0;

                var load = spd > 0.02f ? Math.Max(0.45f, Math.Min(2.4f, mean / (wp * spd))) : 1f;
                var ramp = Smoothing.Clamp01(spd / 0.06f);
                var raw = (BaseAmplitudeBar + PressureSlope * mean) * (0.75f + 0.25f * load) * ramp;
                var ratio = beatsPerSec / DampingCutoffHz;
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
            else if (!turning)
            {
                currentAmplitude = 0f;
            }

            if (currentAmplitude <= 0f)
                return mean;

            var angle = 2.0 * Math.PI * revolutions;
            var wave = (float)(0.85 * Math.Sin(BeatsPerRevolution * angle) + 0.15 * Math.Sin(2.0 * angle + 0.4));
            return Math.Max(0f, mean + currentAmplitude * wave);
        }

        /// <summary>Resets phase and smoothed amplitude.</summary>
        public void Reset()
        {
            revolutions = 0.0;
            currentAmplitude = 0f;
        }
    }
}
