using System;
using System.Linq;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>Coal-only hardware removed from every oil cab, including custom engines.</summary>
    internal static class CoalCabControls
    {
        private static readonly string[] Unused =
        {
            "LocoS060_Interior_Labels/CoalDump", "LocoS282A_Interior_Labels/CoalDump", "Center/FireboxDoor",
            "Center/CoalDump", "Center/Firebox/C_FireboxHandle", "Center/Firebox/IA_FireboxHandle", "Center/Firebox/FireboxDoor_animated",
        };

        // Include inactive VR helpers and label meshes. A hidden renderer alone
        // leaves a working grip. Preserve the stock sim ports and door animator.
        internal static void Disable(Transform interior, string[] extra = null)
        {
            foreach (var path in Unused.Concat(extra ?? Array.Empty<string>()).Distinct())
            {
                var part = interior.Find(path);
                if (part == null)
                    continue;
                foreach (var renderer in part.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;
                foreach (var collider in part.GetComponentsInChildren<Collider>(true))
                    collider.enabled = false;
            }
        }
    }
}
