using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
    /// <summary>
    /// How little coal lies on a zone of the grate, as drawn: under
    /// <see cref="FullCover"/> of an even share it does not cover its zone,
    /// and lies as scattered lumps with the bars between, fewer as there is
    /// less of it; above that it only gets deeper. Nothing steps anywhere
    /// from bare bars up. Depths and masses are shares of the stock pile's
    /// height and of an even share of the grate's coal.
    /// </summary>
    public static class ThinCoal
    {
        /// <summary>The share that covers its zone one lump deep.</summary>
        public const float FullCover = 0.16f;

        /// <summary>How high the scattered lumps' bed stands, at the least.</summary>
        public const float LeastLayer = 0.08f;

        /// <summary>The bed is drawn no deeper than this.</summary>
        public const float Deepest = 1.6f;

        // Over how much of the cover a spot's lumps grow in.
        private const float GrowIn = 0.1f;

        /// <summary>How much of its zone the coal covers, 0 to 1.</summary>
        public static float Cover(float share) => Clamp01(share / FullCover);

        /// <summary>How high the coal stands where it lies.</summary>
        public static float Layer(float share) => Math.Min(Deepest, Math.Max(LeastLayer, share));

        /// <summary>How high it stands on average over its zone.</summary>
        public static float Mean(float share) => Cover(share) * Layer(share);

        /// <summary>
        /// Whether coal lies on a spot, 0 to 1, where its zone is covered by
        /// <paramref name="cover"/>; spots fill in the order of their rank, 0 to 1.
        /// </summary>
        public static float At(float cover, float rank) => Clamp01((cover * (1f + GrowIn) - rank) / GrowIn);

        /// <summary>
        /// What to add to a bed <paramref name="height"/> high over its base
        /// where the cab's own floor lies <paramref name="floor"/> over that
        /// base: thin coal lies on the floor, and a bed that reaches well over
        /// it stands where it did.
        /// </summary>
        public static float OverFloor(float floor, float height) =>
            floor <= 0f ? 0f : Math.Max(0f, floor + Math.Min(Math.Max(0f, height), FullCover) - Math.Max(0f, height));

        // The cap stands this far over the floor inside the edges, as a share of the pile's height.
        private const float CapMargin = 0.1f;

        // Surfaces this close are one floor with some thickness, not a floor with something over it, in m.
        private const float OneFloor = 0.05f;

        /// <summary>
        /// The floor among the surfaces met straight down through a bed, their
        /// heights over its base in m: the lowest, or the top of it where it
        /// has some thickness, and not an arch over it. Null where none is.
        /// </summary>
        public static float? FloorOf(List<float> surfaces)
        {
            if (surfaces == null || surfaces.Count == 0)
                return null;
            surfaces.Sort();
            var floor = surfaces[0];
            for (var i = 1; i < surfaces.Count && surfaces[i] - floor < OneFloor; i++)
                floor = surfaces[i];
            return floor;
        }

        /// <summary>
        /// A floor measured on a grid (NaN where nothing was met), in place:
        /// cells with none take the mean, and the cells round the edge stand
        /// no higher than a little over the highest inside, so the coal dips
        /// behind a hopper's side walls and does not climb them.
        /// </summary>
        public static void Settle(float[] floor, int across, int along)
        {
            var sum = 0f;
            var count = 0;
            foreach (var f in floor)
            {
                if (float.IsNaN(f))
                    continue;
                sum += f;
                count++;
            }
            var mean = count > 0 ? sum / count : 0f;
            var inside = float.NegativeInfinity;
            for (var i = 0; i < floor.Length; i++)
            {
                if (float.IsNaN(floor[i]))
                    floor[i] = mean;
                var x = i % across;
                var z = i / across;
                if (x > 0 && x < across - 1 && z > 0 && z < along - 1)
                    inside = Math.Max(inside, floor[i]);
            }
            for (var i = 0; i < floor.Length; i++)
                floor[i] = Math.Max(0f, Math.Min(floor[i], inside + CapMargin));
        }

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
