using System;

namespace RealisticStackEffects.Core
{
    /// <summary>Virtual mixing throat below a measured chimney mouth.</summary>
    public static class Smokebox
    {
        // Aim for one bore diameter of confined travel. A slow blower stream
        // should not spend a large part of its life hidden inside the engine.
        public const float MaxTransit = 0.05f;

        public static float Recess(float? lipHeight, float boreRadius, float axialSpeed)
        {
            if (!(lipHeight >= 0f) || !(boreRadius > 0f) || !(axialSpeed > 0f))
                return 0f;
            var missing = Math.Max(0f, 2f * boreRadius - lipHeight.Value);
            return Math.Min(missing, axialSpeed * MaxTransit);
        }
    }
}
