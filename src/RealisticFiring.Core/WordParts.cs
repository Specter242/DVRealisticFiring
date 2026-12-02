using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
 public sealed class WordParts<T>
    {
        private ushort gathering;
        private T[] parts = new T[0];
        private bool[] here = new bool[0];
        private int missing;

        /// <summary>Whether a word is here in part.</summary>
        public bool Waiting => missing > 0;

        /// <summary>
        /// Takes part <paramref name="part"/> (from 0) of the
        /// <paramref name="of"/> that word <paramref name="word"/> (a wrapping
        /// count) came in. The whole word's parts in order once this completes
        /// it; null until then, and for a part that is none, is here already,
        /// or is of an older word than the one being gathered.
        /// </summary>
        public IReadOnlyList<T> Take(ushort word, int part, int of, T value)
        {
            if (of < 1 || part < 0 || part >= of)
                return null;
            if (!Waiting || word != gathering)
            {
                if (Waiting && !UpgradeLedger.VersionAtLeast(word, gathering))
                    return null;
                gathering = word;
                parts = new T[of];
                here = new bool[of];
                missing = of;
            }
            if (of != parts.Length || here[part])
                return null;
            here[part] = true;
            parts[part] = value;
            if (--missing > 0)
                return null;
            var whole = parts;
            Clear();
            return whole;
        }

        public void Clear()
        {
            parts = new T[0];
            here = new bool[0];
            missing = 0;
        }

        /// <summary>The slice of <paramref name="items"/> that part <paramref name="part"/> carries, <paramref name="most"/> to a part; none past the end.</summary>
        public static T[] Slice(T[] items, int part, int most)
        {
            var from = part * most;
            var count = items == null ? 0 : Math.Max(0, Math.Min(most, items.Length - from));
            var slice = new T[count];
            if (count > 0)
                Array.Copy(items, from, slice, 0, count);
            return slice;
        }

        /// <summary>How many parts carry <paramref name="count"/> items, <paramref name="most"/> to a part; at least one.</summary>
        public static int Needed(int count, int most) => Math.Max(1, (count + most - 1) / most);
    }
}
