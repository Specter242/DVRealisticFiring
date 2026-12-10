using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Gives a copy of a cab part materials of its own where the part it was copied from wore one another mod
    /// lent it (<see cref="LoanedMaterial"/>; #167). The lender only takes back what it lent the original, so
    /// the copy's would be destroyed under it and draw magenta. Its own is the lent one's settings on the
    /// original's shader, so it draws as the original did. One a lent material, kept for the session: a cab
    /// loaded again reuses them.
    /// </summary>
    internal static class CopiedMaterials
    {
        private static readonly Dictionary<string, Material> Owned = new Dictionary<string, Material>();
        private static Shader original;

        /// <summary>Settles every renderer under <paramref name="copy"/>. Returns how many slots were given their own.</summary>
        internal static int Own(GameObject copy)
        {
            if (copy == null)
                return 0;
            var count = 0;
            foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                var changed = false;
                for (var i = 0; i < materials.Length; i++)
                {
                    var lent = materials[i];
                    if (lent == null || !LoanedMaterial.IsLoaned(lent.name, lent.shader != null ? lent.shader.name : null))
                        continue;
                    var own = OwnFor(lent);
                    if (own == null)
                        continue;
                    materials[i] = own;
                    changed = true;
                    count++;
                }
                if (changed)
                    renderer.sharedMaterials = materials;
            }
            return count;
        }

        private static Material OwnFor(Material lent)
        {
            var key = Key(lent);
            if (Owned.TryGetValue(key, out var kept) && kept != null)
                return kept;
            if (original == null)
                original = Shader.Find(LoanedMaterial.OriginalShader);
            var keywords = lent.shaderKeywords;
            var queue = lent.renderQueue;
            var own = new Material(lent) { name = LoanedMaterial.OriginalName(lent.name), hideFlags = HideFlags.DontUnloadUnusedAsset };
            if (original != null)
            {
                own.shader = original;
                own.shaderKeywords = keywords;
                own.renderQueue = queue;
            }
            Owned[key] = own;
            Main.Mod?.Logger.Log($"a cab copy's material '{own.name}' lent by another mod ('{lent.shader?.name}') replaced with one of its own, on '{own.shader?.name}'");
            return own;
        }

        // The same original's variants share one: its name, its texture, its colour and its keywords.
        private static string Key(Material lent)
        {
            var texture = lent.HasProperty("_MainTex") ? lent.GetTexture("_MainTex") : null;
            var color = lent.HasProperty("_Color") ? lent.GetColor("_Color") : Color.white;
            return string.Join("|", LoanedMaterial.OriginalName(lent.name), texture != null ? texture.GetInstanceID() : 0, color,
                string.Join(",", lent.shaderKeywords.OrderBy(k => k)), lent.renderQueue);
        }
    }
}
