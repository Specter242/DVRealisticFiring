using System;
using System.Collections.Generic;

namespace RealisticStackEffects.Core
{
 public static class StackLayout
    {
        /// <summary>Systems emitting this close together, m, are one stack's.</summary>
        public const float SameStack = 0.3f;

        /// <summary>The most stacks an engine is given (a quadruple Kylchap's four).</summary>
        public const int MostStacks = 4;

        /// <summary>
        /// The stack each point belongs to, numbered from 0 in the order
        /// their first point comes; points within <see cref="SameStack"/> of
        /// a stack's first point are its. Past <see cref="MostStacks"/>, the
        /// rest join the nearest stack.
        /// </summary>
        public static int[] Group(IReadOnlyList<(float X, float Y, float Z)> points)
        {
            if (points == null)
                throw new ArgumentNullException(nameof(points));
            var stackOf = new int[points.Count];
            var firsts = new List<(float X, float Y, float Z)>();
            for (var i = 0; i < points.Count; i++)
            {
                var nearest = -1;
                var nearestSq = float.PositiveInfinity;
                for (var s = 0; s < firsts.Count; s++)
                {
                    var d = DistanceSq(points[i], firsts[s]);
                    if (d < nearestSq)
                    {
                        nearestSq = d;
                        nearest = s;
                    }
                }
                if (nearest >= 0 && (nearestSq <= SameStack * SameStack || firsts.Count >= MostStacks))
                    stackOf[i] = nearest;
                else
                {
                    stackOf[i] = firsts.Count;
                    firsts.Add(points[i]);
                }
            }
            return stackOf;
        }

        /// <summary>How many stacks the points make.</summary>
        public static int Count(IReadOnlyList<(float X, float Y, float Z)> points)
        {
            var most = -1;
            foreach (var s in Group(points))
                most = Math.Max(most, s);
            return most + 1;
        }

        /// <summary>Each of <paramref name="stacks"/> stacks' share of the exhaust.</summary>
        public static float Share(int stacks) => 1f / Math.Max(1, stacks);

        private static float DistanceSq((float X, float Y, float Z) a, (float X, float Y, float Z) b)
        {
            var x = a.X - b.X;
            var y = a.Y - b.Y;
            var z = a.Z - b.Z;
            return x * x + y * y + z * z;
        }
    }
}
