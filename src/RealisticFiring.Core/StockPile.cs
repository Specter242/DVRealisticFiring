using System;

namespace RealisticFiring.Core
{
    /// <summary>Where a cab's stock coal pile stands, in its pivot's own units along the bed's up.</summary>
    public static class StockPile
    {
        // A scale this small is none: the pile has no height when empty.
        private const float NoScale = 1e-3f;

        /// <summary>
        /// The empty pile's foot and top. A pile scaled up from nothing
        /// (<paramref name="emptyScale"/> 0) lies flat at its pivot when
        /// empty, wherever its mesh stands over it full, and whatever coal was
        /// in the box as it was measured; any other is as measured.
        /// </summary>
        public static (float Foot, float Top) Extent(float emptyScale, float foot, float top) =>
            Math.Abs(emptyScale) < NoScale ? (0f, 0f) : (foot, top);
    }
}
