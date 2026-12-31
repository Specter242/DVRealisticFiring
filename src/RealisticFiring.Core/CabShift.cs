using RealisticStackEffects.Core;

namespace RealisticFiring.Core
{
 public static class CabShift
    {
        /// <summary>A move shorter than this, m, is rounding in the game's own reparenting, not a moved cab.</summary>
        public const float Least = CabDisplacement.Least;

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
            (float X, float Y, float Z)? cabPoint, (float X, float Y, float Z)? cabPointPrefab) =>
            CabDisplacement.Of(loadedInterior, interiorPrefab, cabPoint, cabPointPrefab);

        /// <summary>Whether <paramref name="shift"/> moves the cab at all.</summary>
        public static bool Moves((float X, float Y, float Z) shift) => shift.X != 0f || shift.Y != 0f || shift.Z != 0f;
    }
}
