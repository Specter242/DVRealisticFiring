using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Where a shed's steam and water stands go beside a track on a map whose
    /// maker says nothing (tracker #292): as near the wanted place as keeps the
    /// stands and their coiled hoses clear of every track and of each other.
    /// The steps and sizes are the Murphy Branch map's own
    /// (tools/murphy/realistic_firing.py there); it also knows its buildings,
    /// which a game still streaming them in does not.
    /// </summary>
    public static class MapShedPlan
    {
        /// <summary>Nothing of a stand nearer than this to a track's centre line, m.</summary>
        public const float TrackClearance = 2.2f;

        // A stand's riser, its frame, and its hose's coil: along its facing and to its right, and how wide, m.
        private static readonly (float Along, float Right, float Radius)[] Parts =
        {
            (0f, 0f, 0.42f), (0.905f, 0f, 0.25f), (0.005f, 0.9f, 0.6f),
        };
        private static readonly float[] Shifts = { 0f, 2f, -2f, 4f, -4f, 6f, -6f, 8f, -8f, 10f, -10f, 14f, -14f, 18f, -18f };
        private static readonly float[] Asides = { 2.7f, 2.85f, 3.1f, 3.4f, 3.8f, 4.2f };
        private static readonly float[] Waters = { 4.8f, -4.8f, 3.2f, -3.2f, 2.4f, -2.4f };
        // Kept in from a track's ends, m.
        private const float FromEnd = 3f;

        /// <summary>The places found: the steam stand's along the track and to its right (left when negative), and the water stand's along the steam stand's facing.</summary>
        public readonly struct Places
        {
            public Places(float along, float aside, float water)
            {
                Along = along;
                Aside = aside;
                Water = water;
            }

            public float Along { get; }
            public float Aside { get; }
            public float Water { get; }
        }

        /// <summary>
        /// A pair of stands beside <paramref name="line"/> (its ground-plane
        /// points), near <paramref name="desired"/> m along it, on
        /// <paramref name="side"/> (1 right, -1 left) where that is clear;
        /// along and side taken from its end when <paramref name="fromEnd"/>.
        /// The ground they take joins <paramref name="taken"/>. Null where no
        /// place is clear.
        /// </summary>
        public static Places? Stands(IReadOnlyList<(float X, float Z)> line, bool fromEnd, float desired, int side,
            IEnumerable<IReadOnlyList<(float X, float Z)>> others, List<(float X, float Z, float Radius)> taken)
        {
            if (line == null || line.Count < 2)
                return null;
            var tracks = new List<IReadOnlyList<(float X, float Z)>> { line };
            if (others != null)
                tracks.AddRange(others);
            var length = Length(line);
            var first = side < 0 ? -1 : 1;
            foreach (var shift in Shifts)
            {
                var along = desired + shift;
                if (along < FromEnd || along > length - FromEnd)
                    continue;
                At(line, fromEnd ? length - along : along, out var x, out var z, out var fx, out var fz);
                if (fromEnd)
                {
                    fx = -fx;
                    fz = -fz;
                }
                foreach (var sign in new[] { first, -first })
                foreach (var aside in Asides)
                {
                    // Facing along the track, back along it on its left: its coil away from the track either way.
                    float sx = x + fz * sign * aside, sz = z - fx * sign * aside, dx = fx * sign, dz = fz * sign;
                    var steam = Ground(sx, sz, dx, dz);
                    if (!Clear(steam, tracks, taken))
                        continue;
                    foreach (var water in Waters)
                    {
                        var beside = Ground(sx + dx * water, sz + dz * water, dx, dz);
                        if (!Clear(beside, tracks, taken))
                            continue;
                        taken?.AddRange(steam);
                        taken?.AddRange(beside);
                        return new Places(along, sign * aside, water);
                    }
                }
            }
            return null;
        }

        /// <summary>The length of a line's ground-plane points, m.</summary>
        public static float Length(IReadOnlyList<(float X, float Z)> line)
        {
            var length = 0f;
            for (var i = 1; line != null && i < line.Count; i++)
                length += Distance(line[i - 1], line[i]);
            return length;
        }

        /// <summary>How far along <paramref name="line"/> its nearest point to (<paramref name="x"/>, <paramref name="z"/>) is, and how far off that stands, m.</summary>
        public static (float Along, float Off) Nearest(IReadOnlyList<(float X, float Z)> line, float x, float z)
        {
            var best = (Along: 0f, Off: float.PositiveInfinity);
            var run = 0f;
            for (var i = 1; line != null && i < line.Count; i++)
            {
                var (a, b) = (line[i - 1], line[i]);
                var step = Distance(a, b);
                if (step < 1e-4f)
                    continue;
                var t = Math.Max(0f, Math.Min(1f, ((x - a.X) * (b.X - a.X) + (z - a.Z) * (b.Z - a.Z)) / (step * step)));
                var off = Distance((a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t), (x, z));
                if (off < best.Off)
                    best = (run + t * step, off);
                run += step;
            }
            return best;
        }

        private static List<(float X, float Z, float Radius)> Ground(float x, float z, float dx, float dz)
        {
            var ground = new List<(float X, float Z, float Radius)>(Parts.Length);
            foreach (var (along, right, radius) in Parts)
                ground.Add((x + dx * along + dz * right, z + dz * along - dx * right, radius));
            return ground;
        }

        private static bool Clear(List<(float X, float Z, float Radius)> ground, List<IReadOnlyList<(float X, float Z)>> tracks,
            List<(float X, float Z, float Radius)> taken)
        {
            foreach (var part in ground)
            {
                if (taken != null)
                    foreach (var other in taken)
                        if (Distance((part.X, part.Z), (other.X, other.Z)) < part.Radius + other.Radius)
                            return false;
                foreach (var track in tracks)
                    if (SupplyPlan.DistanceToLine(part.X, part.Z, track) < part.Radius + TrackClearance)
                        return false;
            }
            return true;
        }

        private static void At(IReadOnlyList<(float X, float Z)> line, float along, out float x, out float z, out float fx, out float fz)
        {
            (x, z) = line[0];
            fx = 0f;
            fz = 1f;
            for (var i = 1; i < line.Count; i++)
            {
                var step = Distance(line[i - 1], line[i]);
                if (step < 1e-4f)
                    continue;
                fx = (line[i].X - line[i - 1].X) / step;
                fz = (line[i].Z - line[i - 1].Z) / step;
                x = line[i - 1].X + fx * Math.Min(along, step);
                z = line[i - 1].Z + fz * Math.Min(along, step);
                if (along <= step)
                    return;
                along -= step;
            }
        }

        private static float Distance((float X, float Z) a, (float X, float Z) b)
        {
            var (x, z) = (a.X - b.X, a.Z - b.Z);
            return (float)Math.Sqrt(x * x + z * z);
        }
    }
}
