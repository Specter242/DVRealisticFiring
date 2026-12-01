using System;

namespace RealisticFiring.Core
{
 public static class CabShift
    {
        /// <summary>A move shorter than this, m, is rounding in the game's own reparenting, not a moved cab.</summary>
        public const float Least = 0.005f;

        /// <summary>
        /// The cab's shift in the car's frame (x across, y up, z along), m:
        /// the loaded interior's place under the interior holder against the
        /// place the game gives it (its prefab's), where the cab is loaded;
        /// else the cab's teleport point (<c>[cab]</c>) against its place in
        /// the car's prefab; else none. The loaded interior comes first: the
        /// mod's parts are built in it and move with it, so its own place is
        /// the one they are seated by, even in the frame between another
        /// mod moving the teleport point and moving the interior.
        /// </summary>
        public static (float X, float Y, float Z) Of(
            (float X, float Y, float Z)? loadedInterior, (float X, float Y, float Z)? interiorPrefab,
            (float X, float Y, float Z)? cabPoint, (float X, float Y, float Z)? cabPointPrefab)
        {
            if (loadedInterior.HasValue && interiorPrefab.HasValue)
                return Significant(Minus(loadedInterior.Value, interiorPrefab.Value));
            if (cabPoint.HasValue && cabPointPrefab.HasValue)
                return Significant(Minus(cabPoint.Value, cabPointPrefab.Value));
            return (0f, 0f, 0f);
        }

        /// <summary>Whether <paramref name="shift"/> moves the cab at all.</summary>
        public static bool Moves((float X, float Y, float Z) shift) => shift.X != 0f || shift.Y != 0f || shift.Z != 0f;

        private static (float X, float Y, float Z) Minus((float X, float Y, float Z) a, (float X, float Y, float Z) b) =>
            (a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        private static (float X, float Y, float Z) Significant((float X, float Y, float Z) v) =>
            Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z) < Least ? (0f, 0f, 0f) : v;
    }
}
