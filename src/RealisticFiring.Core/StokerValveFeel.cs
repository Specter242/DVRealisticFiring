using System;

namespace RealisticFiring.Core
{
 public static class StokerValveFeel
    {
        /// <summary>
        /// A stoker throttle's handwheel shut to full, turns (inferred: no
        /// source gives it; a globe valve opens fully at a quarter of its bore,
        /// about 2 to 3 turns on a 1 to 1¼ in. valve's stem).
        /// </summary>
        public const float Turns = 3f;

        /// <summary>The wheel's own travel in the cab, degrees (StokerValveTravel: 165 either side).</summary>
        public const float Travel = 330f;

        /// <summary>The share of the game's drag a wheel of <paramref name="travel"/> degrees takes to feel like <paramref name="turns"/> turns, 0.05 to 1.</summary>
        public static float Sensitivity(float turns = Turns, float travel = Travel)
        {
            if (float.IsNaN(turns) || float.IsNaN(travel) || !(turns > 0f) || !(travel > 0f))
                return 1f;
            return Math.Max(0.05f, Math.Min(1f, travel / (turns * 360f)));
        }
    }
}
