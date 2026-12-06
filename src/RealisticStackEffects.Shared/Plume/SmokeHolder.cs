using UnityEngine;

namespace RealisticStackEffects
{
    /// <summary>
    /// Where the custom chimney effects hang: the stock smoke's parent, or
    /// the nearest one above it that isn't scaled to nothing. A maker's
    /// prefab can hold its smoke under an object scaled to zero (the BR95's
    /// 'SteamSmoke' reader): the stock systems ignore their parents' scale,
    /// but the custom ones scale with them and were drawn at no size
    /// (tracker #169, 2026-12-06).
    /// </summary>
    internal static class SmokeHolder
    {
        internal static Transform Unshrunk(Transform parent)
        {
            var t = parent;
            while (t != null && Shrunk(t.lossyScale))
                t = t.parent;
            return t;
        }

        internal static bool Shrunk(Vector3 scale) =>
            Mathf.Abs(scale.x) < 1e-3f || Mathf.Abs(scale.y) < 1e-3f || Mathf.Abs(scale.z) < 1e-3f;
    }
}
