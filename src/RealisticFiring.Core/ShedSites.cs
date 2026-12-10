using System;
using System.Collections.Generic;
using System.Linq;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Which of the shed stands' sites a map can have, and how often to look
    /// for the ones not built yet (tracker #239). The stands are set in the
    /// code for the stock map's roundhouses and shops; another map (Murphy
    /// Branch) has none of their tracks, so looking for them every 2 s, a
    /// scene-wide search each time, cost about 50 ms every 2 s there for
    /// nothing. Only a site whose tracks the map has is looked for.
    /// </summary>
    public static class ShedSites
    {
        /// <summary>
        /// The keys of the sites the map can have: a roundhouse with a stall
        /// whose track ID begins with its prefix, a shop whose track is there.
        /// </summary>
        public static List<string> Expected(IEnumerable<string> trackIds,
            IEnumerable<(string Key, string StallPrefix)> roundhouses,
            IEnumerable<(string Key, string Track)> shops)
        {
            var ids = new HashSet<string>(trackIds.Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
            var expected = new List<string>();
            foreach (var (key, prefix) in roundhouses)
                if (ids.Any(id => id.StartsWith(prefix, StringComparison.Ordinal)))
                    expected.Add(key);
            foreach (var (key, track) in shops)
                if (ids.Contains(track))
                    expected.Add(key);
            return expected;
        }
    }

    /// <summary>
    /// How long to wait before looking again for sites not found yet: soon at
    /// first, then twice as long after each look that finds nothing new, up
    /// to <see cref="Longest"/>, and soon again once something is found or a
    /// built site goes.
    /// </summary>
    public sealed class ScanBackoff
    {
        public ScanBackoff(float first, float longest)
        {
            if (first <= 0f || longest < first)
                throw new ArgumentOutOfRangeException(nameof(longest));
            First = first;
            Longest = longest;
            Interval = first;
        }

        public float First { get; }
        public float Longest { get; }

        /// <summary>The wait before the next look, s.</summary>
        public float Interval { get; private set; }

        /// <summary>The wait after a look: <see cref="First"/> when it found something, else longer.</summary>
        public float After(bool foundSomething)
        {
            var wait = Interval;
            Interval = foundSomething ? First : Math.Min(Longest, Interval * 2f);
            return foundSomething ? First : wait;
        }

        public void Reset() => Interval = First;
    }
}
