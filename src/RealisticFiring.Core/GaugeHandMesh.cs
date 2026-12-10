using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
 public static class GaugeHandMesh
    {
        // The stacking, in the stock gauge's units: the first hand's underside this far over the face (clear
        // of the printed scale), each hand this thick, its boss's dome this much proud of its top, and each
        // further hand a clear gap over the one below's dome.
        public const float FirstBase = 0.0014f;
        public const float Thickness = 0.0014f;
        public const float CapRise = 0.0010f;
        public const float LayerGap = 0.0006f;

        private const float HubRadius = 0.0042f;
        private const float HubRadiusStep = 0.0011f;
        private const float MinHubRadius = 0.0020f;
        private const int HubSides = 20;

        /// <summary>A hand's outline and height, m.</summary>
        public readonly struct Shape
        {
            public Shape(float length, float tail, float rootWidth, float tipWidth, float tailWidth, float bottom, float thickness,
                float hubRadius, float capRise)
            {
                Length = length;
                Tail = tail;
                RootWidth = rootWidth;
                TipWidth = tipWidth;
                TailWidth = tailWidth;
                Bottom = bottom;
                Thickness = thickness;
                HubRadius = hubRadius;
                CapRise = capRise;
            }

            /// <summary>From the arbor to the tip.</summary>
            public float Length { get; }

            /// <summary>From the arbor back to the tail's end.</summary>
            public float Tail { get; }

            /// <summary>Across at the arbor, its widest.</summary>
            public float RootWidth { get; }

            public float TipWidth { get; }

            public float TailWidth { get; }

            /// <summary>Its underside's height over the face.</summary>
            public float Bottom { get; }

            public float Thickness { get; }

            public float HubRadius { get; }

            /// <summary>How far the boss's domed cap stands over the pointer's top at its middle.</summary>
            public float CapRise { get; }

            /// <summary>Its highest point over the face: the boss's cap.</summary>
            public float Top => Bottom + Thickness + CapRise;
        }

        /// <summary>A built mesh: positions and normals as x, y, z triples, and triangles as index triples.</summary>
        public sealed class Built
        {
            internal Built(List<float> positions, List<float> normals, List<int> triangles)
            {
                Positions = positions.ToArray();
                Normals = normals.ToArray();
                Triangles = triangles.ToArray();
            }

            public float[] Positions { get; }
            public float[] Normals { get; }
            public int[] Triangles { get; }
            public int VertexCount => Positions.Length / 3;
        }

        /// <summary>
        /// The <paramref name="layer"/>th hand on a dial (0 nearest the face), reaching <paramref name="length"/>
        /// from its arbor: proportioned as the stock S282 gauge's own hand, on its own layer.
        /// </summary>
        public static Shape ForLayer(int layer, float length)
        {
            if (layer < 0)
                throw new ArgumentOutOfRangeException(nameof(layer));
            if (!(length > 0f))
                throw new ArgumentOutOfRangeException(nameof(length));
            var bottom = FirstBase + layer * (Thickness + CapRise + LayerGap);
            var hub = Math.Max(MinHubRadius, HubRadius - layer * HubRadiusStep);
            return new Shape(length, 0.22f * length, 0.0046f, 0.0008f, 0.0032f, bottom, Thickness, hub, CapRise);
        }

        /// <summary>The solid hand: pointer, tail, boss and cap, flat shaded.</summary>
        public static Built Build(Shape s)
        {
            var b = new Builder();
            // The outline, counterclockwise from above: the tail's end, the root (widest), the tip.
            var outline = new[]
            {
                (-s.Tail, -s.TailWidth / 2f),
                (0f, -s.RootWidth / 2f),
                (s.Length, -s.TipWidth / 2f),
                (s.Length, s.TipWidth / 2f),
                (0f, s.RootWidth / 2f),
                (-s.Tail, s.TailWidth / 2f),
            };
            var z0 = s.Bottom;
            var z1 = s.Bottom + s.Thickness;
            b.Polygon(outline, z1, up: true);
            b.Polygon(outline, z0, up: false);
            b.Walls(outline, z0, z1);

            // The boss: a short drum over the pointer's top, then a low dome.
            var hubTop = z1 + 0.5f * s.CapRise;
            var ring = new (float X, float Y)[HubSides];
            for (var i = 0; i < HubSides; i++)
            {
                var a = 2.0 * Math.PI * i / HubSides;
                ring[i] = ((float)(s.HubRadius * Math.Cos(a)), (float)(s.HubRadius * Math.Sin(a)));
            }
            b.Walls(ring, z0, hubTop);
            b.Polygon(ring, z0, up: false);
            b.Dome(ring, hubTop, z1 + s.CapRise);
            return b.Done();
        }

        private sealed class Builder
        {
            private readonly List<float> positions = new List<float>();
            private readonly List<float> normals = new List<float>();
            private readonly List<int> triangles = new List<int>();

            public Built Done() => new Built(positions, normals, triangles);

            private int Vertex(float x, float y, float z, (float X, float Y, float Z) n)
            {
                positions.Add(x);
                positions.Add(y);
                positions.Add(z);
                normals.Add(n.X);
                normals.Add(n.Y);
                normals.Add(n.Z);
                return positions.Count / 3 - 1;
            }

            // A triangle wound so its front faces along the given outward normal.
            private void Triangle(int a, int b, int c, (float X, float Y, float Z) outward)
            {
                var (ax, ay, az) = At(a);
                var (bx, by, bz) = At(b);
                var (cx, cy, cz) = At(c);
                var (ux, uy, uz) = (bx - ax, by - ay, bz - az);
                var (vx, vy, vz) = (cx - ax, cy - ay, cz - az);
                var nx = uy * vz - uz * vy;
                var ny = uz * vx - ux * vz;
                var nz = ux * vy - uy * vx;
                if (nx * outward.X + ny * outward.Y + nz * outward.Z < 0f)
                    (b, c) = (c, b);
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }

            private (float, float, float) At(int i) => (positions[3 * i], positions[3 * i + 1], positions[3 * i + 2]);

            // A convex outline's flat face at height z, up toward the reader or down to the dial.
            public void Polygon((float X, float Y)[] outline, float z, bool up)
            {
                var n = (0f, 0f, up ? 1f : -1f);
                var ids = new int[outline.Length];
                for (var i = 0; i < outline.Length; i++)
                    ids[i] = Vertex(outline[i].X, outline[i].Y, z, n);
                for (var i = 1; i < ids.Length - 1; i++)
                    Triangle(ids[0], ids[i], ids[i + 1], n);
            }

            // The upright walls round a convex outline from z0 to z1, each flat and facing out.
            public void Walls((float X, float Y)[] outline, float z0, float z1)
            {
                var cx = 0f;
                var cy = 0f;
                foreach (var (x, y) in outline)
                {
                    cx += x;
                    cy += y;
                }
                cx /= outline.Length;
                cy /= outline.Length;
                for (var i = 0; i < outline.Length; i++)
                {
                    var (x0, y0) = outline[i];
                    var (x1, y1) = outline[(i + 1) % outline.Length];
                    var ex = x1 - x0;
                    var ey = y1 - y0;
                    var length = (float)Math.Sqrt(ex * ex + ey * ey);
                    if (length < 1e-7f)
                        continue;
                    var n = (ey / length, -ex / length, 0f);
                    if (n.Item1 * ((x0 + x1) / 2f - cx) + n.Item2 * ((y0 + y1) / 2f - cy) < 0f)
                        n = (-n.Item1, -n.Item2, 0f);
                    var a = Vertex(x0, y0, z0, n);
                    var b = Vertex(x1, y1, z0, n);
                    var c = Vertex(x1, y1, z1, n);
                    var d = Vertex(x0, y0, z1, n);
                    Triangle(a, b, c, n);
                    Triangle(a, c, d, n);
                }
            }

            // A low dome over a ring at height z rising to apex, in facets, each facing out and up.
            public void Dome((float X, float Y)[] ring, float z, float apex)
            {
                for (var i = 0; i < ring.Length; i++)
                {
                    var (x0, y0) = ring[i];
                    var (x1, y1) = ring[(i + 1) % ring.Length];
                    // The facet's normal: across the rim edge and up the slope.
                    var ux = x0 - 0f;
                    var uy = y0 - 0f;
                    var uz = z - apex;
                    var vx = x1;
                    var vy = y1;
                    var vz = z - apex;
                    var nx = uy * vz - uz * vy;
                    var ny = uz * vx - ux * vz;
                    var nz = ux * vy - uy * vx;
                    if (nz < 0f)
                    {
                        nx = -nx;
                        ny = -ny;
                        nz = -nz;
                    }
                    var length = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    var n = (nx / length, ny / length, nz / length);
                    var top = Vertex(0f, 0f, apex, n);
                    var a = Vertex(x0, y0, z, n);
                    var b = Vertex(x1, y1, z, n);
                    Triangle(top, a, b, n);
                }
            }
        }
    }
}
