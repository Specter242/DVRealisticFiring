using System.Collections.Generic;
using DvMp.Api;
using RealisticFiring.Items;
using UnityEngine;

namespace RealisticFiring.DvMp
{
 internal static class StartingFuelSync
    {
        private const float SendEvery = 0.5f;

        // An unchanged item's state is sent again this often, for a message lost on the way, s.
        private const float RefreshEvery = 5f;

        // How near the item a player acting on it stands, m (the Multiplayer add-on's 25 m²).
        private const float Reach = 5f;

        // A supply place fills what is set down by it while its player is within its stocking range (150 m).
        private const float FillReach = 160f;

        private static ushort sent, stateSeq;
        private static int dropsLogged;

        private static string ActionName(byte action) =>
            action == StartingFuelItem.OilAction ? "oiling" : action == StartingFuelItem.IgniteAction ? "lighting"
            : action == StartingFuelItem.UseAction ? "use" : action == StartingFuelItem.TakeAction ? "take"
            : action == StartingFuelItem.FillAction ? "fill" : "taken piece";
        private static float due;

        // The last request and state heard from each player, so an older one is dropped.
        private static readonly Dictionary<byte, ushort> requests = new Dictionary<byte, ushort>();
        private static readonly Dictionary<byte, ushort> states = new Dictionary<byte, ushort>();

        // What was last sent of each item this game simulates.
        private static Dictionary<uint, (Wire.FuelEntry Entry, float At)> lastSent = new Dictionary<uint, (Wire.FuelEntry, float)>();
        private static Dictionary<uint, (Wire.FuelEntry Entry, float At)> nextSent = new Dictionary<uint, (Wire.FuelEntry, float)>();
        private static readonly List<Wire.FuelEntry> changed = new List<Wire.FuelEntry>();

        internal static void Register()
        {
            DvMpApi.RegisterHandler(Wire.FuelAction, Integration.Handler("a player's starting fuel request", OnAction));
            DvMpApi.RegisterHandler(Wire.FuelState, Integration.Handler("starting fuel's state", OnState));
        }

        internal static void Clear()
        {
            requests.Clear();
            states.Clear();
            dropsLogged = 0;
            lastSent.Clear();
            due = 0f;
        }

        internal static void Forget(byte player)
        {
            requests.Remove(player);
            states.Remove(player);
        }

        /// <summary>To the game simulating the item: every other game hears it, and only that one carries it out.</summary>
        internal static void SendAction(StartingFuelItem item, int action)
        {
            if (item == null || action < 0 || action > StartingFuelItem.LastAction || !DvMpApi.TryGetItemId(item.Item, out var id))
                return;
            DvMpApi.SendToOthers(Wire.FuelAction, Wire.FuelActionMessage(id, ++sent, (byte)action));
        }

        private static void OnAction(byte player, byte[] payload)
        {
            if (!Wire.ReadFuelAction(payload, out var id, out var seq, out var action))
                return;
            if (requests.TryGetValue(player, out var prior) && !Shed.ShedNet.Newer(seq, prior))
                return;
            requests[player] = seq;
            if (!DvMpApi.TryGetItem(id, out var found) || found == null)
                return;
            var item = found.GetComponent<StartingFuelItem>();
            // Another game's to carry out, or gone.
            if (item == null || item.Consumed || !DvMpApi.IsItemSimulatedHere(found))
                return;
            var reach = action == StartingFuelItem.FillAction ? FillReach : Reach;
            if (!DvMpApi.TryGetPlace(player, out var at, out _) || (at - item.transform.position).sqrMagnitude > reach * reach)
            {
                // Logged: a guest's oiling that never took (session 2026-12-06) left no trace.
                if (dropsLogged < 20)
                {
                    dropsLogged++;
                    Integration.Log($"player {player}'s {ActionName(action)} on {item.Kind} (item {id}) refused: "
                        + (DvMpApi.TryGetPlace(player, out var seen, out _) ? $"{Vector3.Distance(seen, item.transform.position):0.0} m from it here, beyond {reach:0} m" : "the player is not shown here"));
                }
                return;
            }
            // A crate someone holds stays theirs to use. (A piece already taken into a hand,
            // TookAction, is counted whoever holds the crate.)
            if (action == StartingFuelItem.TakeAction && item.Held)
                return;
            item.ApplyAction(action);
        }

        /// <summary>Each frame: the fuel and counts of the items this game simulates that changed, to the others.</summary>
        internal static void Tick(float now)
        {
            if (now < due)
                return;
            due = now + SendEvery;
            changed.Clear();
            nextSent.Clear();
            foreach (var item in StartingFuelItem.Live)
            {
                if (item == null || item.Consumed || item.Item == null || !DvMpApi.TryGetItemId(item.Item, out var id)
                    || !DvMpApi.IsItemSimulatedHere(item.Item))
                    continue;
                var entry = new Wire.FuelEntry
                {
                    Item = id,
                    Oil = Mathf.Max(0f, item.Rag.Oil),
                    Lit = item.Rag.Lit,
                    Count = (byte)Mathf.Clamp(item.Count, 0, FireStartingItems.ContainerCapacity),
                };
                var at = now;
                if (lastSent.TryGetValue(id, out var last) && Same(last.Entry, entry) && now - last.At < RefreshEvery)
                    at = last.At;
                else
                    changed.Add(entry);
                nextSent[id] = (entry, at);
            }
            // Items no longer simulated here are forgotten, so one coming back is sent at once.
            var swap = lastSent;
            lastSent = nextSent;
            nextSent = swap;
            if (changed.Count == 0)
                return;
            var seq = ++stateSeq;
            for (var from = 0; from < changed.Count; from += Wire.MostFuelEntries)
                DvMpApi.SendToOthers(Wire.FuelState, Wire.FuelStateMessage(seq, changed, from, Mathf.Min(Wire.MostFuelEntries, changed.Count - from)), reliable: false);
        }

        private static bool Same(Wire.FuelEntry a, Wire.FuelEntry b) => a.Oil == b.Oil && a.Lit == b.Lit && a.Count == b.Count;

        private static void OnState(byte player, byte[] payload)
        {
            if (!Wire.ReadFuelState(payload, out var seq, out var entries))
                return;
            // One send may take several messages under one number.
            if (states.TryGetValue(player, out var prior) && seq != prior && !Shed.ShedNet.Newer(seq, prior))
                return;
            states[player] = seq;
            foreach (var e in entries)
            {
                if (!DvMpApi.TryGetItem(e.Item, out var found) || found == null || DvMpApi.IsItemSimulatedHere(found))
                    continue;
                var item = found.GetComponent<StartingFuelItem>();
                if (item == null || item.Consumed)
                    continue;
                item.Rag.Restore(e.Oil, e.Lit);
                item.Count = e.Count;
            }
        }
    }
}
