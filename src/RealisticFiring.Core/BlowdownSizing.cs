using System;

namespace RealisticFiring.Core
{
 public static class BlowdownSizing
    {
        /// <summary>The least share of the glass a second a full-open blowdown takes.</summary>
        public const float LeastGlassShare = 0.01f;

        /// <summary>The most share of the glass a second a full-open blowdown takes.</summary>
        public const float MostGlassShare = 0.015f;

        /// <summary>
        /// The share of a glass holding <paramref name="glassMass"/> kg that a
        /// blowdown of <paramref name="rate"/> kg/s takes each second, or NaN
        /// for a glass that holds nothing.
        /// </summary>
        public static float GlassShareASecond(float rate, float glassMass) =>
            glassMass > 0f && rate >= 0f && !float.IsInfinity(glassMass) && !float.IsInfinity(rate)
                ? rate / glassMass
                : float.NaN;

        /// <summary>Whether <paramref name="rate"/> kg/s takes 1 to 1.5 % of a <paramref name="glassMass"/> kg glass a second.</summary>
        public static bool InBand(float rate, float glassMass)
        {
            var share = GlassShareASecond(rate, glassMass);
            return share >= LeastGlassShare && share <= MostGlassShare;
        }

        /// <summary>The share of the glass a burst of <paramref name="seconds"/> wide open takes.</summary>
        public static float BurstShare(float rate, float glassMass, float seconds) =>
            GlassShareASecond(rate, glassMass) * Math.Max(0f, seconds);
    }
}
