using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RealisticFiring.Multiplayer
{
    /// <summary>
    /// On a client: which of the host's snapshots under a network ID come
    /// after the last one shown (review AUDIT-3, 2026-12-02). They go
    /// unreliably, and reliably but unordered, so an older one can land after
    /// a newer and would put the car's readings back. The host counts every
    /// car's snapshots in one count that never starts over, so a car that
    /// takes a network ID after another's is always past the other's last,
    /// and nothing is forgotten with a car.
    ///
    /// What was sent of a car gone since can be newer than the last shown,
    /// and the car spawned in its place can have its GUID and network ID
    /// (review, 2026-12-02). So the host says how far its count is ahead of
    /// each spawn, and a car takes no snapshot of that or before: each car its
    /// own, as it spawns, so one that stood already is as it was. Kept apart
    /// from the Multiplayer mod's types, so the checks run it without a session.
    /// </summary>
    internal sealed class SnapshotOrder
    {
        private sealed class Floor
        {
            public uint Sequence;
        }

        private readonly Dictionary<ushort, uint> shown = new Dictionary<ushort, uint>();

        // By the car itself: whatever its GUID, and not kept past it.
        private ConditionalWeakTable<TrainCar, Floor> floors = new ConditionalWeakTable<TrainCar, Floor>();
        private uint? floor;

        /// <summary>Whether count <paramref name="a"/> comes after <paramref name="b"/>, wrapping.</summary>
        internal static bool Newer(uint a, uint b) => unchecked((int)(a - b)) > 0;

        /// <summary>The host has sent <paramref name="sequence"/> snapshots: those of cars spawned from now on come after.</summary>
        public void HearFloor(uint sequence)
        {
            if (!floor.HasValue || Newer(sequence, floor.Value))
                floor = sequence;
        }

        /// <summary><paramref name="car"/> is being spawned. The game pools its cars, so it may have been another before.</summary>
        public void Spawned(TrainCar car)
        {
            floors.Remove(car);
            if (floor.HasValue)
                floors.Add(car, new Floor { Sequence = floor.Value });
        }

        /// <summary>
        /// Whether to show the host's <paramref name="sequence"/>th snapshot,
        /// of <paramref name="car"/>, which has <paramref name="netId"/> now
        /// (the caller has seen that it is that car's GUID); taken, it is the
        /// last shown.
        /// </summary>
        public bool Accept(TrainCar car, ushort netId, uint sequence)
        {
            if (floors.TryGetValue(car, out var from) && !Newer(sequence, from.Sequence))
                return false;
            if (shown.TryGetValue(netId, out var last) && !Newer(sequence, last))
                return false;
            shown[netId] = sequence;
            // The last shown is past it now, and stays so when the count wraps.
            floors.Remove(car);
            return true;
        }

        /// <summary>Forgets them all: another session's host counts its own.</summary>
        public void Clear()
        {
            shown.Clear();
            floors = new ConditionalWeakTable<TrainCar, Floor>();
            floor = null;
        }
    }
}
