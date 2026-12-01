using System.Collections.Generic;
using System.Linq;
using DV.Utils;
using HarmonyLib;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Items
{
 internal static class SupplyLitter
    {
        // After a world loads, loose crates wait this long, s: the game parents saved items to their cars as it loads.
        private const float SettleTime = 30f;
        private static Transform world;
        private static float sweepFrom;

        /// <summary>Clears what <see cref="SupplyPlan.Clears"/> says goes; called every 5 s with a player in the world.</summary>
        internal static void Sweep()
        {
            if (Net.ItemsRemote) return;
            var root = WorldMover.OriginShiftParent;
            if (root == null || !AStartGameData.carsAndJobsLoadingFinished || LoadingScreenManager.IsLoading) return;
            if (!ReferenceEquals(root, world))
            {
                world = root;
                sweepFrom = Time.time + SettleTime;
            }
            ClearLostAndFound();
            var player = PlayerManager.PlayerTransform;
            var storage = SingletonBehaviour<StorageController>.Instance;
            if (Time.time < sweepFrom || player == null || storage == null || ItemsShared) return;
            var cleared = new List<string>();
            foreach (var item in StartingFuelItem.Live.ToList())
            {
                if (item == null || !item.Clears(storage, Vector3.Distance(item.transform.position, player.position))) continue;
                cleared.Add(FireStartingItems.Name(item.Kind).ToLowerInvariant());
                item.Clear();
            }
            if (cleared.Count > 0)
                Main.Mod.Logger.Log($"Starting supplies: cleared away {Count(cleared)} left lying over {SupplyPlan.ClearReach:F0} m from the player");
        }

        /// <summary>Clears every crate and tin in the Lost &amp; Found; the host's (or a game whose items are its own) alone.</summary>
        internal static void ClearLostAndFound()
        {
            var storage = SingletonBehaviour<StorageController>.Instance;
            if (Net.ItemsRemote || storage == null || storage.StorageLostAndFound == null) return;
            var cleared = new List<string>();
            foreach (var item in storage.StorageLostAndFound.GetStorageItemList().ToList())
            {
                // Lost & Found's items sleep inactive, so they are not among the live ones.
                var fuel = item != null ? item.GetComponent<StartingFuelItem>() : null;
                if (fuel == null || !fuel.Clears(storage, float.NaN)) continue;
                cleared.Add(FireStartingItems.Name(fuel.Kind).ToLowerInvariant());
                fuel.Clear();
            }
            if (cleared.Count > 0)
                Main.Mod.Logger.Log($"Starting supplies: cleared away {Count(cleared)} from the Lost & Found");
        }

        // Whether this game's world items are shared with other players' (the Multiplayer mod's 0.1.16 shares none).
        private static bool ItemsShared => Net.InSession && Net.ItemsSharedCheck != null && Net.ItemsSharedCheck();

        private static string Count(List<string> names) =>
            string.Join(", ", names.GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}{(g.Count() > 1 ? "s" : "")}"));
    }

    /// <summary>
    /// Keeps a stashed crate or tin (<see cref="StartingFuelItem.Stashed"/>)
    /// where it is when the game sweeps the world's items to the Lost &amp;
    /// Found: its summon buttons there, from home and vehicles too
    /// (<c>LostAndFoundItemsSummoner</c>), and a fast travel's sweep (which
    /// already passes items aboard cars). The sweep passes items that are
    /// nobody's, so a stashed one reads as nobody's for its length. Then any
    /// crate or tin it did take, one lying loose, is cleared away at once
    /// (<see cref="SupplyLitter.ClearLostAndFound"/>).
    /// </summary>
    [HarmonyPatch(typeof(StorageController), nameof(StorageController.MoveItemsFromWorldToLostAndFound))]
    internal static class SupplySweepPatch
    {
        private static void Prefix(StorageController __instance, out List<InventoryItemSpec> __state)
        {
            __state = null;
            var items = __instance != null && __instance.StorageWorld != null ? __instance.StorageWorld.GetStorageItemList() : null;
            if (items == null) return;
            foreach (var item in items)
            {
                var fuel = item != null ? item.GetComponent<StartingFuelItem>() : null;
                if (fuel == null || !FireStartingItems.IsContainer(fuel.Kind) || !fuel.Stashed) continue;
                var spec = item.InventorySpecs;
                if (spec == null || !spec.BelongsToPlayer) continue;
                spec.BelongsToPlayer = false;
                (__state ?? (__state = new List<InventoryItemSpec>())).Add(spec);
            }
        }

        private static void Postfix() => SupplyLitter.ClearLostAndFound();

        // Each stashed one is the player's again, whatever the sweep did.
        private static void Finalizer(List<InventoryItemSpec> __state)
        {
            if (__state == null) return;
            foreach (var spec in __state)
                if (spec != null) spec.BelongsToPlayer = true;
        }
    }
}
