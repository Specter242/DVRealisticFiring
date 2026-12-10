using System;

namespace RealisticStackEffects.Core
{
    /// <summary>A retiring parcel completes its fade even after crossing the faintness threshold.</summary>
    public struct PlumeRetirement
    {
        private bool retiring;
        private float started;

        public float Fade(float now, bool retire, float duration)
        {
            if (!retiring && retire)
            {
                retiring = true;
                started = now;
            }
            if (!retiring) return 1f;
            if (!(duration > 0f)) return 0f;
            var left = Math.Max(0f, Math.Min(1f, 1f - (now - started) / duration));
            var eased = left * left * (3f - 2f * left);
            return eased * eased;
        }

 public static float Tail(float opacity, float faint)
        {
            var limit = Math.Max(faint, PlumeRise.Invisible);
            var t = Math.Max(0f, Math.Min(1f, (opacity - limit) / (limit * (TailBand - 1f))));
            return t * t * (3f - 2f * t);
        }

        /// <summary>The tail's top, as a multiple of the faintness limit: above it a parcel shows whole.</summary>
        public const float TailBand = 2f;

        public static bool ShouldRetire(float age, float fadeIn, float opacity, float faint, bool formed, bool survives) =>
            !survives || age > fadeIn && formed && opacity < Math.Max(faint, PlumeRise.Invisible);
    }
}
