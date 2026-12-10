using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
 public static class MeshShells
    {
        // Corners closer than this, m, are one corner.
        private const double Weld = 1e-5;

        // Shells smaller than this volume, m³, have no inside to judge (a flat card, a sliver).
        private const double MinVolume = 1e-9;

        /// <summary>
        /// Reverses the winding and normals of every shell whose faces look inward, in place. Returns how many
        /// triangles were turned.
        /// </summary>
        /// <param name="positions">The vertices, each x, y, z.</param>
        /// <param name="normals">Their normals, each x, y, z; turned with their shell. May be null.</param>
        /// <param name="triangles">Index triples.</param>
        public static int TurnOutward(IReadOnlyList<float[]> positions, IList<float[]> normals, int[] triangles)
        {
            if (positions == null)
                throw new ArgumentNullException(nameof(positions));
            if (triangles == null)
                throw new ArgumentNullException(nameof(triangles));
            if (triangles.Length % 3 != 0)
                throw new ArgumentException("Triangles come in threes", nameof(triangles));

            // Weld corners by position, then join each triangle's corners.
            var welded = new int[positions.Count];
            var ids = new Dictionary<(long, long, long), int>();
            for (var i = 0; i < positions.Count; i++)
            {
                var p = positions[i];
                var key = ((long)Math.Round(p[0] / Weld), (long)Math.Round(p[1] / Weld), (long)Math.Round(p[2] / Weld));
                if (!ids.TryGetValue(key, out var id))
                {
                    id = ids.Count;
                    ids.Add(key, id);
                }
                welded[i] = id;
            }
            var parent = new int[ids.Count];
            for (var i = 0; i < parent.Length; i++)
                parent[i] = i;
            int Root(int x)
            {
                while (parent[x] != x)
                    x = parent[x] = parent[parent[x]];
                return x;
            }
            for (var t = 0; t < triangles.Length; t += 3)
            {
                var a = Root(welded[triangles[t]]);
                parent[Root(welded[triangles[t + 1]])] = a;
                parent[Root(welded[triangles[t + 2]])] = a;
            }

            // Each shell's signed volume.
            var volume = new Dictionary<int, double>();
            for (var t = 0; t < triangles.Length; t += 3)
            {
                var shell = Root(welded[triangles[t]]);
                var a = positions[triangles[t]];
                var b = positions[triangles[t + 1]];
                var c = positions[triangles[t + 2]];
                var v = (a[0] * ((double)b[1] * c[2] - (double)b[2] * c[1])
                         - a[1] * ((double)b[0] * c[2] - (double)b[2] * c[0])
                         + a[2] * ((double)b[0] * c[1] - (double)b[1] * c[0])) / 6.0;
                volume.TryGetValue(shell, out var sum);
                volume[shell] = sum + v;
            }

            // Turn the inward ones: their triangles' winding, and their corners' normals once each.
            var turned = 0;
            var normalTurned = new bool[positions.Count];
            for (var t = 0; t < triangles.Length; t += 3)
            {
                if (!(volume[Root(welded[triangles[t]])] < -MinVolume))
                    continue;
                (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
                turned++;
                if (normals == null)
                    continue;
                for (var k = 0; k < 3; k++)
                {
                    var i = triangles[t + k];
                    if (normalTurned[i])
                        continue;
                    normalTurned[i] = true;
                    var n = normals[i];
                    normals[i] = new[] { -n[0], -n[1], -n[2] };
                }
            }
            return turned;
        }
    }
}
