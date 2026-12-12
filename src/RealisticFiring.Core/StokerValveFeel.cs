using System;

namespace RealisticFiring.Core
{
 public static class StokerValveFeel
    {
        /// <summary>
        /// A stoker throttle's handwheel shut to full, turns (two full turns =
        /// 720° of physical wheel travel on the multi-turn stoker valve).
        /// </summary>
        public const float Turns = MultiTurnValve.DefaultTurns;

        /// <summary>The wheel's own travel in the cab, degrees (720° = two full turns).</summary>
        public const float Travel = MultiTurnValve.DefaultTotalDegrees;

        /// <summary>The share of the game's drag a wheel of <paramref name="travel"/> degrees takes to feel like <paramref name="turns"/> turns, 0.05 to 1.</summary>
        public static float Sensitivity(float turns = Turns, float travel = Travel)
        {
            if (float.IsNaN(turns) || float.IsNaN(travel) || !(turns > 0f) || !(travel > 0f))
                return 1f;
            return Math.Max(0.05f, Math.Min(1f, travel / (turns * 360f)));
        }
    }
}
