using System.Collections.Generic;
using System.Linq;

namespace RealisticFiring
{
 internal sealed class GuestActions
    {
        /// <summary>The least time between two of the same action from one guest, in s.</summary>
        public const float LeastInterval = 0.2f;

        // The last heard of each guest on each engine: a guest numbers its actions across them all, so one engine's
        // later action would otherwise drop another's that lands after it.
        private readonly Dictionary<(byte Player, uint Engine), ushort> pumpHeard = new Dictionary<(byte, uint), ushort>();
        private readonly Dictionary<(byte Player, uint Engine), ushort> callHeard = new Dictionary<(byte, uint), ushort>();
        private readonly Dictionary<(byte Player, uint Engine), ushort> stopHeard = new Dictionary<(byte, uint), ushort>();
        private readonly Dictionary<int, uint> lastAt = new Dictionary<int, uint>();

        /// <summary>
        /// Whether to carry out <paramref name="action"/> from
        /// <paramref name="player"/> on <paramref name="engine"/> (its network ID), sent as their <paramref name="seq"/>th,
        /// at the session's <paramref name="tick"/> of
        /// <paramref name="ticksPerSecond"/>.
        /// </summary>
        public bool Accept(byte player, uint engine, FireAction action, float value, ushort seq, uint tick, uint ticksPerSecond)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return false;
            switch (action)
            {
                case FireAction.SetValveStop:
                    // A delayed set must never put the stop back after a release.
                    if (value < 0f || value > 1f || stopHeard.TryGetValue((player, engine), out var lastStop) && !Shed.ShedNet.Newer(seq, lastStop))
                        return false;
                    stopHeard[(player, engine)] = seq;
                    return true;
                case FireAction.HandPumpOn:
                case FireAction.HandPumpOff:
                    if (pumpHeard.TryGetValue((player, engine), out var heard) && !Shed.ShedNet.Newer(seq, heard))
                        return false;
                    pumpHeard[(player, engine)] = seq;
                    return true;
                case FireAction.FiremanCall:
                    if (callHeard.TryGetValue((player, engine), out var called) && !Shed.ShedNet.Newer(seq, called))
                        return false;
                    callHeard[(player, engine)] = seq;
                    return true;
                case FireAction.Shake:
                case FireAction.Wiggle:
                case FireAction.Rake:
                case FireAction.Slice:
                case FireAction.Push:
                case FireAction.Shovelful:
                case FireAction.Sand:
                case FireAction.Wood:
                case FireAction.Rag:
                case FireAction.StoveWood:
                case FireAction.StoveRag:
                case FireAction.StoveIgnite:
                case FireAction.StoveDoorToggle:
                case FireAction.Ignite:
                    var key = player << 8 | (byte)action;
                    var least = (uint)(LeastInterval * (ticksPerSecond > 0u ? ticksPerSecond : 1u));
                    if (lastAt.TryGetValue(key, out var last) && tick - last < least)
                        return false;
                    lastAt[key] = tick;
                    return true;
                default:
                    return true;
            }
        }

        /// <summary>Forgets a guest who left.</summary>
        public void Forget(byte player)
        {
            foreach (var heard in new[] { pumpHeard, callHeard, stopHeard })
                foreach (var key in heard.Keys.Where(k => k.Player == player).ToList())
                    heard.Remove(key);
            for (var action = 0; action < 256; action++)
                lastAt.Remove(player << 8 | action);
        }

        public void Clear()
        {
            pumpHeard.Clear();
            callHeard.Clear();
            stopHeard.Clear();
            lastAt.Clear();
        }
    }
}
