using UnityEngine;

namespace RealisticStackEffects
{
    // Sample once at release. Neighbors share a gust even when they are
    // advanced on different frames. A rising wind bunches new steam up
    // against the slower steam ahead. A falling wind draws out a thin neck.
    internal readonly struct IdleWisp
    {
        internal readonly float Drift;
        internal readonly float Stretch;

        internal static float Strength(float amount, float speed) =>
            Mathf.Clamp01(amount) * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.5f, 4f, speed));

        internal IdleWisp(float released)
        {
            var slow = 2.3f * released;
            var fast = 5.1f * released + 1.7f;
            Drift = 0.42f * Mathf.Sin(slow) + 0.18f * Mathf.Sin(fast);
            // Negative slope of Drift, normalized to [0, 1] from bunch to neck.
            Stretch = 0.5f - 0.256f * Mathf.Cos(slow) - 0.244f * Mathf.Cos(fast);
        }
    }
}
