using System;

namespace RealisticStackEffects.Core
{
    /// <summary>
    /// One chuff's upward momentum wave propagating through the near-stack plume
    /// (<see cref="PlumeSurge"/>): accelerates the center of the existing column
    /// as it passes while pushing the outer shoulders gently outward into a roll.
    /// </summary>
    public struct SurgeWave
    {
        /// <summary>Current crest height above the stack lip, m.</summary>
        public float Height;

        /// <summary>Initial crest propagation speed leaving the lip, m/s.</summary>
        public float Speed0;

        /// <summary>Beat strength behind this wave, 0 to 1.</summary>
        public float Strength;

        /// <summary>Remaining amplitude after entrainment decay with height (0 = retired).</summary>
        public float Alive;
    }

    /// <summary>
    /// Propagating exhaust surge waves and continuous pipe-flow shear across the
    /// chimney plume: every beat sends a smooth velocity wave up through the
    /// existing smoke column (fastest down the centerline, slower and rolling
    /// outward on the shoulders) instead of shooting disconnected fast puffs
    /// through passive fog.
    /// </summary>
    public static class PlumeSurge
    {
        private const float MinWaveSpeed = 4.5f;
        private const float MaxWaveHeight = 8f;
        private const float RetireThreshold = 0.03f;

        /// <summary>Starts a new surge wave at the stack lip.</summary>
        public static SurgeWave Begin(float crestSpeed, float strength, float initialAge = 0f, float decayHeight = 3.5f)
        {
            var wave = new SurgeWave
            {
                Height = 0f,
                Speed0 = Math.Max(MinWaveSpeed, crestSpeed),
                Strength = Clamp01(strength),
                Alive = strength > 1e-3f ? 1f : 0f,
            };
            if (initialAge > 0f && wave.Alive > 0f)
                Step(ref wave, initialAge, decayHeight);
            return wave;
        }

        /// <summary>Advances a surge wave's crest upward and decays its energy as the jet widens.</summary>
        public static void Step(ref SurgeWave wave, float dt, float decayHeight = 3.5f)
        {
            if (wave.Alive <= 0f || dt <= 0f)
                return;
            var decay = Math.Max(0.5f, decayHeight);
            var speed = MinWaveSpeed + Math.Max(0f, wave.Speed0 - MinWaveSpeed) * (float)Math.Exp(-wave.Height / decay);
            wave.Height += speed * dt;
            var alive = (float)Math.Exp(-wave.Height / (decay * 1.15f));
            wave.Alive = wave.Height > MaxWaveHeight || alive < RetireThreshold ? 0f : alive;
        }

        /// <summary>
        /// Smooth parabolic pipe-flow launch speed across radial fraction
        /// <paramref name="radial"/> (0 centerline to 1 chimney wall).
        /// </summary>
        public static float PipeSpeed(float radial, float coreSpeed, float edgeSpeed)
        {
            var u = Clamp01(radial);
            return edgeSpeed + (coreSpeed - edgeSpeed) * (1f - u * u);
        }

        /// <summary>
        /// Samples <paramref name="wave"/> at <paramref name="height"/> m above the lip
        /// and continuous radial fraction <paramref name="radial"/> (0 center to 1 edge).
        /// Returns normalized upward center surge <paramref name="upBoost"/> (0..1) and
        /// vortex-ring outward/wake shoulder velocity factor <paramref name="radialBulge"/>.
        /// </summary>
        public static void Sample(SurgeWave wave, float height, float radial, float coreFocus,
            out float upBoost, out float radialBulge) =>
            Sample(wave, height, Across(radial, coreFocus), out upBoost, out radialBulge);

        /// <summary>
        /// A particle's place across the jet, the same for every wave
        /// (<see cref="Across(float, float)"/>): its core profile and its
        /// vortex-ring shoulder.
        /// </summary>
        public readonly struct Place
        {
            public readonly float Core;
            public readonly float Shoulder;

            public Place(float core, float shoulder)
            {
                Core = core;
                Shoulder = shoulder;
            }
        }

        /// <summary>
        /// The radial terms of <see cref="Sample(SurgeWave, float, Place, out float, out float)"/>
        /// at radial fraction <paramref name="radial"/> (0 center to 1 edge): worked out once
        /// for all of a particle's waves.
        /// </summary>
        public static Place Across(float radial, float coreFocus)
        {
            var u = Clamp01(radial);
            var focus = Math.Max(0.2f, coreFocus);
            var coreProfile = (float)Math.Exp(-(u * u) / (focus * focus));
            // Vortex-ring shoulder roll: zero on the centerline, strongest on the
            // mid-to-outer shoulders; pushes outward ahead of/at the crest and
            // gently entrains inward behind it.
            var du = u - 0.68f;
            var shoulder = u * (float)Math.Exp(-(du * du) / 0.25f);
            return new Place(coreProfile, shoulder);
        }

        /// <summary>
        /// <see cref="Sample(SurgeWave, float, float, float, out float, out float)"/> with
        /// the particle's radial terms (<see cref="Across(float, float)"/>) given.
        /// </summary>
        public static void Sample(SurgeWave wave, float height, Place place, out float upBoost, out float radialBulge)
        {
            upBoost = 0f;
            radialBulge = 0f;
            if (wave.Alive <= 0f || height < 0f)
                return;
            var sigma = 0.65f + 0.14f * wave.Height;
            var dh = height - wave.Height;
            // Too far from the crest for its axial weight to reach 1e-3
            // (ln 1000 = 6.908, with room for rounding): no exponential.
            if (dh * dh > 13.83f * sigma * sigma)
                return;
            var axial = (float)Math.Exp(-(dh * dh) / (2f * sigma * sigma));
            if (axial < 1e-3f)
                return;

            var amp = wave.Strength * wave.Alive * axial;
            upBoost = amp * place.Core;
            // Pushes outward ahead of/at the crest, entrains inward behind it.
            var phase = (dh + 0.2f * sigma) / sigma;
            var curl = (float)Math.Tanh(phase * 1.4f);
            if (curl < 0f)
                curl *= 0.3f;
            radialBulge = amp * place.Shoulder * curl;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
