using System.Linq;
using DV.Shops;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace RealisticFiring.Items
{
    /// <summary>
    /// A copy of the clinometer's shelf tag made the mod's own. The tag holds
    /// its price plate (the branch with the name and price texts, the plate
    /// behind them, and the scanner's collider) and a pile of nine models,
    /// eight of which stayed round the mod's item (tracker #143, read in game
    /// 2026-12-02). As the Comms Tablet's.
    /// </summary>
    internal static class ShelfTag
    {
        private static readonly AccessTools.FieldRef<ScanItemCashRegisterModule, TextMeshPro> NameText =
            AccessTools.FieldRefAccess<ScanItemCashRegisterModule, TextMeshPro>("itemNameText");
        private static readonly AccessTools.FieldRef<ScanItemCashRegisterModule, TextMeshPro> PriceText =
            AccessTools.FieldRefAccess<ScanItemCashRegisterModule, TextMeshPro>("itemPriceText");

        // Leaning back this far, its front edge this far in from the shelf's, m.
        private const float Lean = 20f, Front = 0.08f;

        /// <summary>Leaves only the price plate of <paramref name="copy"/>, still inactive.</summary>
        internal static void Clear(GameObject copy)
        {
            var tag = copy.GetComponent<ScanItemCashRegisterModule>();
            var name = NameText(tag);
            var price = PriceText(tag);
            if (name == null && price == null)
                return;
            foreach (var child in copy.transform.Cast<Transform>().ToArray())
            {
                if (name != null && name.transform.IsChildOf(child) || price != null && price.transform.IsChildOf(child))
                    continue;
                Object.DestroyImmediate(child.gameObject);
            }
        }

        /// <summary>
        /// Stands <paramref name="display"/>, <paramref name="height"/> m by
        /// <paramref name="thickness"/>, on the shelf, leaning back, its -z
        /// face to the shopper. The tag's z is out of the shelf and its
        /// y = 0 the shelf's top.
        /// </summary>
        internal static void Stand(Transform display, float height, float thickness)
        {
            var lean = Lean * Mathf.Deg2Rad;
            display.localRotation = Quaternion.LookRotation(new Vector3(0f, -Mathf.Sin(lean), -Mathf.Cos(lean)), new Vector3(0f, Mathf.Cos(lean), -Mathf.Sin(lean)));
            display.localPosition = new Vector3(0f, 0.5f * (height * Mathf.Cos(lean) + thickness * Mathf.Sin(lean)), -Front - 0.5f * height * Mathf.Sin(lean));
        }

        /// <summary>Whether a tag is one of the mod's clinometer copies.</summary>
        internal static bool IsOurs(ScanItemCashRegisterModule tag) => tag != null && tag.sellingItemSpec != null
            && (tag.sellingItemSpec.ItemPrefabName == ChecklistBooklet.PrefabName || tag.sellingItemSpec.ItemPrefabName == FiringTablet.PrefabName);
    }

    /// <summary>
    /// The shelves place the tags in turn, at random, and stop at the first
    /// that finds no space; it would hang where the tags start. One of the
    /// mod's left so is hidden.
    /// </summary>
    [HarmonyPatch(typeof(ShopShelves), nameof(ShopShelves.SpawnShopItems))]
    internal static class ShelfTagPlace
    {
        private static void Prefix(Shop shop, out (ScanItemCashRegisterModule Tag, Vector3 At)[] __state) =>
            __state = shop == null || shop.scanItemResourceModules == null ? null
                : shop.scanItemResourceModules.Where(ShelfTag.IsOurs).Select(t => (t, t.transform.position)).ToArray();

        private static void Postfix(Shop shop, bool __result, (ScanItemCashRegisterModule Tag, Vector3 At)[] __state)
        {
            if (__result || __state == null)
                return;
            foreach (var (tag, at) in __state)
            {
                if (tag == null || tag.transform.position != at)
                    continue;
                tag.gameObject.SetActive(false);
                Main.Mod?.Logger.Warning($"No space on the shelves of {shop.name} for {tag.sellingItemSpec.ItemPrefabName}; it is not sold there this time");
            }
        }
    }
}
