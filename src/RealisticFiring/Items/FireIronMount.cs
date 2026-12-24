using System;
using DV.Customization.Gadgets.Implementations;
using DV.Items;
using HarmonyLib;
using UnityEngine;

namespace RealisticFiring.Items
{
    // RF-239. The stock mount only tries the origin when horizontal. When
    // vertical it slides within the shovel's short range. Both can reject
    // the longer iron even when the full length fits beside the holder.
    [HarmonyPatch(typeof(SnapPointGadgetSliding), "CalculateSlide")]
    internal static class FireIronMount
    {
        private delegate bool SpaceCheck(SnapPointGadgetSliding mount, Vector3 start, Vector3 end);
        private static readonly SpaceCheck Clear = (SpaceCheck)Delegate.CreateDelegate(typeof(SpaceCheck),
            AccessTools.DeclaredMethod(typeof(SnapPointGadgetSliding), "OverlapSpaceCheck"));

        private static void Postfix(SnapPointGadgetSliding __instance, SnappableItem __0, float ___cylinderRadius,
            ref (bool valid, Vector3 position) __result)
        {
            if (__result.valid || __0 == null || __0.Item == null || __0.GetComponent<FireIronUse>() == null)
                return;
            if (TrySlide(__instance, __0.Item.InventorySpecs.PreviewBounds, ___cylinderRadius, out float offset))
                __result = (true, new Vector3(0f, 0f, offset));
        }

        private static bool TrySlide(SnapPointGadgetSliding mount, Bounds bounds, float radius, out float offset)
        {
            var holder = mount.transform;
            var origin = holder.position;
            var axis = holder.forward;
            // Use the game's capsule and collision filters for both the ghost
            // and the actual snap. Leave the mount's other eligibility checks alone.
            bool Fits(float from, float to) =>
                Clear(mount, origin + axis * (from + radius), origin + axis * (to - radius));
            return TryFit(bounds.min.z, bounds.max.z, Fits, out offset);
        }

        internal static bool TryFit(float ring, float tip, Func<float, float, bool> fits, out float offset)
        {
            // Move the obstructed end toward the holder. Keep the jaws on
            // the straight bar, at least 5 cm from the ring and the blade.
            offset = 0f;
            bool bladeBlocked = !fits(0f, tip);
            bool ringBlocked = !fits(ring, 0f);
            if (bladeBlocked == ringBlocked)
                return false;
            float limit = bladeBlocked ? FireIronMesh.BladeStart - 0.05f : FireIronMesh.BarStart + 0.05f;
            bool EndFits(float z) => bladeBlocked ? fits(0f, tip - z) : fits(ring - z, 0f);
            if (!EndFits(limit))
                return false;

            // Find the smallest shift that clears that end, then check the
            // entire iron. Shifting any farther only crowds the other end.
            float blocked = 0f;
            for (int i = 0; i < 9; ++i)
            {
                float mid = (blocked + limit) * 0.5f;
                if (EndFits(mid))
                    limit = mid;
                else
                    blocked = mid;
            }
            offset = limit;
            return fits(ring - offset, tip - offset);
        }
    }
}
