using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// How many steps each click of the mouse wheel, or press of a key, moves
    /// a finely stepped valve: one, so it can be set exactly, and more as the
    /// same turning goes on, so its whole travel is a spin of the wheel rather
    /// than a hundred clicks. The game sends one click as several scrolls in
    /// consecutive physics steps; those count once.
    /// </summary>
    public sealed class FineScroll
    {
        /// <summary>Scrolls this close together, s, are one click (deduplicates same-frame repeats without dropping 50 Hz FixedUpdate wheel clicks).</summary>
        public const float OneClick = 0.015f;

        /// <summary>A pause this long, s, or a turn back begins again at one step.</summary>
        public const float Pause = 0.35f;

        private float last = float.NegativeInfinity;
        private float taken = float.NegativeInfinity;
        private int direction;
        private int run;

        /// <summary>The steps a click of a run moves: 1 % on the first click for exact setting, 2 % through clicks 2–4, then 4 % and 6 % on a brisk spin.</summary>
        public static int StepsOf(int click) => click <= 1 ? 1 : click <= 4 ? 2 : click <= 7 ? 4 : 6;

        /// <summary>A scroll at <paramref name="now"/>, s, up (+1) or down (-1): the steps to move, signed; 0 within a click.</summary>
        public int Take(float now, int way)
        {
            way = Math.Sign(way);
            if (way == 0)
                return 0;
            var fresh = way != direction || !(now - last < Pause);
            last = now;
            if (!fresh && now - taken < OneClick)
                return 0;
            taken = now;
            direction = way;
            run = fresh ? 1 : Math.Min(run + 1, 1000);
            return way * StepsOf(run);
        }
    }
}
