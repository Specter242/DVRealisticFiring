using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    internal sealed partial class ZonedCoalBed
    {
        private const float FloorCovers = 0.8f;
        // Looked for from this far over the pile's top down to this far under its base, in m.
        private const float FloorAbove = 0.3f;
        private const float FloorBelow = 0.03f;
        private const int FloorAcross = 8;
        private const int FloorAlong = 12;
        // A triangle this far or more to the side of a ray isn't tried against it, in m: far over what a float rounds by.
        private const float FloorBeside = 0.01f;

        // Each zone's cover and the height of its coal where it lies.
        private readonly float[] thinCover = new float[GrateLayout.ZoneCount];
        private readonly float[] thinLayer = new float[GrateLayout.ZoneCount];
        // The order the relief's cells fill in, 0 to 1.
        private float[] ranks;
        // The cab's floor over the bed's base on the relief's grid, as a share of the pile's height; null with none.
        private float[] floorHeights;

        internal const int ScatterAcross = ReliefAcross;
        internal const int ScatterAlong = ReliefAlong;

        /// <summary>Whether any zone's coal leaves bars bare.</summary>
        internal bool Scattered { get; private set; }

        private void SetThin(int zone, float coal)
        {
            var share = coal / zoneShare;
            thinCover[zone] = ThinCoal.Cover(share);
            thinLayer[zone] = ThinCoal.Layer(share);
            heights[zone] = ThinCoal.Mean(share);
            empty[zone] = 1f - thinCover[zone];
        }

        private void MeasureScatter()
        {
            Scattered = false;
            for (var i = 0; i < thinCover.Length; i++)
                Scattered |= thinCover[i] < 1f;
        }

        // Whether coal lies on a cell of the relief's grid, 0 to 1.
        private float CoalOn(int cell, float across, float along)
        {
            if (ranks == null)
            {
                var random = new System.Random(152);
                ranks = new float[ReliefAcross * ReliefAlong];
                for (var i = 0; i < ranks.Length; i++)
                    ranks[i] = (float)random.NextDouble();
            }
            return ThinCoal.At(Linear(thinCover, across, along), ranks[cell]);
        }

        private float CoalOn(float across, float along)
        {
            var i = Mathf.Clamp((int)(across * ReliefAcross), 0, ReliefAcross - 1);
            var j = Mathf.Clamp((int)(along * ReliefAlong), 0, ReliefAlong - 1);
            return CoalOn(j * ReliefAcross + i, across, along);
        }

        /// <summary>
        /// The zones' state for the lumps' shaders with the thin coal
        /// scattered, on the relief's grid: the height, the heat, the green
        /// share, and the ash.
        /// </summary>
        internal void FillScatter(Color[] pixels)
        {
            for (var j = 0; j < ReliefAlong; j++)
            for (var i = 0; i < ReliefAcross; i++)
            {
                var across = (i + 0.5f) / ReliefAcross;
                var along = (j + 0.5f) / ReliefAlong;
                var k = j * ReliefAcross + i;
                var on = CoalOn(k, across, along);
                pixels[k] = new Color(on * Linear(thinLayer, across, along), on * Linear(heat, across, along),
                    Linear(cover, across, along), Linear(ash, across, along));
            }
        }

        // A zone value as a shader reads it from a 3 by 3 texture.
        private static float Linear(float[] values, float across, float along)
        {
            var x = Mathf.Clamp(across * GrateLayout.Columns - 0.5f, 0f, GrateLayout.Columns - 1f);
            var z = Mathf.Clamp(along * GrateLayout.Rows - 0.5f, 0f, GrateLayout.Rows - 1f);
            var c = Mathf.Min((int)x, GrateLayout.Columns - 2);
            var r = Mathf.Min((int)z, GrateLayout.Rows - 2);
            var a = Mathf.Lerp(values[(int)GrateLayout.At(r, c)], values[(int)GrateLayout.At(r, c + 1)], x - c);
            var b = Mathf.Lerp(values[(int)GrateLayout.At(r + 1, c)], values[(int)GrateLayout.At(r + 1, c + 1)], x - c);
            return Mathf.Lerp(a, b, z - r);
        }

        // How far the floor lifts the bed at a cell, as a share of the pile's
        // height: over the door's slope too, which would take it down again.
        private float FloorLiftAt(int cell, float across, float along) =>
            floorHeights == null ? 0f
                : ThinCoal.OverFloor(floorHeights[cell], Sample(heights, across, along)) / Mathf.Max(0.3f, Mathf.SmoothStep(0f, 1f, along / DoorSlope));

        // The cab's own floor over the bed's base, where one mesh beside the
        // fire lies over most of it: found once, the lowest surface straight
        // down through a coarse grid, from over the pile's top, as a hopper's
        // sides stand over it. Returns a phrase for the log, whatever it finds.
        private string FindFloor(Transform fire, (float Door, float Front)? known)
        {
            var origin = BedPoint(0f, 0f, 0f);
            var up = BedPoint(0f, 0f, 1f) - origin;
            var reach = up.magnitude;
            if (reach < 0.01f)
                return ", thin coal on the base: the pile has no depth to look for a floor in";
            var down = -up / reach;
            if (known is (float door, float front))
            {
                // A sloping floor measured beforehand: its mesh can't be read in game (the BR95's).
                var sloping = new float[FloorAcross * FloorAlong];
                for (var j = 0; j < FloorAlong; j++)
                for (var i = 0; i < FloorAcross; i++)
                    sloping[j * FloorAcross + i] = (Mathf.Lerp(door, front, (j + 0.5f) / FloorAlong) - floorLift) / reach;
                LayOn(sloping, reach);
                return $", thin coal laid on the box's known floor, {front * 100f:F0} cm over the empty pile at the front and {door * 100f:F0} at the door";
            }
            float[] best = null;
            var bestName = "";
            var bestCover = 0f;
            var bestMean = 0f;
            var nearName = "";
            var nearCover = 0f;
            var unreadable = 0;
            var from = new Vector3[FloorAcross * FloorAlong];
            for (var j = 0; j < FloorAlong; j++)
            for (var i = 0; i < FloorAcross; i++)
                from[j * FloorAcross + i] = BedPoint((i + 0.5f) / FloorAcross, (j + 0.5f) / FloorAlong, 1f) - down * FloorAbove;
            foreach (var filter in FloorMeshes(fire))
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null || filter.transform.IsChildOf(pivot) || effects != null && filter.transform.IsChildOf(effects))
                    continue;
                var box = renderer.bounds;
                box.Expand(0.05f);
                if (!box.Contains(BedPoint(0.5f, 0.5f, 0.5f)) && !box.Contains(BedPoint(0.5f, 0.5f, 0f)))
                    continue;
                if (!mesh.isReadable)
                {
                    unreadable++;
                    continue;
                }
                var points = mesh.vertices.Select(filter.transform.TransformPoint).ToArray();
                var found = Met(from, down, points, mesh.triangles, FloorAbove + reach + FloorBelow)
                    .Select(at => ThinCoal.FloorOf(at.ConvertAll(d => FloorAbove + reach - d)) / reach ?? float.NaN).ToArray();
                var covers = found.Count(f => !float.IsNaN(f)) / (float)found.Length;
                if (covers > nearCover)
                {
                    nearCover = covers;
                    nearName = filter.name;
                }
                if (covers < FloorCovers)
                    continue;
                var mean = found.Where(f => !float.IsNaN(f)).Average();
                if (best == null || mean > bestMean)
                {
                    best = found;
                    bestMean = mean;
                    bestCover = covers;
                    bestName = filter.name;
                }
            }
            if (best == null)
            {
                return $", thin coal on the base: no floor under {FloorCovers:P0} of the bed"
                       + (nearCover > 0f ? $" ('{nearName}' under {nearCover:P0})" : "")
                       + (unreadable > 0 ? $", {unreadable} meshes there not readable" : "");
            }
            var measured = best.Where(f => !float.IsNaN(f)).ToArray();
            var seen = $"{measured.Min() * reach * 100f:F0} to {measured.Max() * reach * 100f:F0} cm";
            LayOn(best, reach);
            return $", thin coal laid on '{bestName}', under {bestCover:P0} of the bed, {seen} over the base; lifted {best.Min() * reach * 100f:F0} to {best.Max() * reach * 100f:F0} cm";
        }

        private void LayOn(float[] best, float reach)
        {
            ThinCoal.Settle(best, FloorAcross, FloorAlong);
            floorHeights = new float[ReliefAcross * ReliefAlong];
            for (var j = 0; j < ReliefAlong; j++)
            for (var i = 0; i < ReliefAcross; i++)
            {
                var x = Mathf.Clamp((i + 0.5f) / ReliefAcross * FloorAcross - 0.5f, 0f, FloorAcross - 1f);
                var z = Mathf.Clamp((j + 0.5f) / ReliefAlong * FloorAlong - 0.5f, 0f, FloorAlong - 1f);
                var i0 = Mathf.Min((int)x, FloorAcross - 2);
                var j0 = Mathf.Min((int)z, FloorAlong - 2);
                float V(int c, int r) => Mathf.Max(0f, best[r * FloorAcross + c] - FloorSink / reach);
                floorHeights[j * ReliefAcross + i] = Mathf.Lerp(
                    Mathf.Lerp(V(i0, j0), V(i0 + 1, j0), x - i0),
                    Mathf.Lerp(V(i0, j0 + 1), V(i0 + 1, j0 + 1), x - i0), z - j0);
            }
        }

        // The meshes the floor may be among: the cab's, or the pile's own neighbors.
        private IEnumerable<MeshFilter> FloorMeshes(Transform fire)
        {
            var top = fire;
            while (top.parent != null && top.GetComponent<TrainCarInteriorObject>() == null && top.parent.GetComponent<TrainCar>() == null)
                top = top.parent;
            return (top.GetComponent<TrainCarInteriorObject>() != null ? top : pivot.parent).GetComponentsInChildren<MeshFilter>();
        }

        // How far down each ray meets the triangles, nearer than 'within'. Only
        // the triangles a ray passes are worked out: every ray against every
        // triangle of the S282's cab took 700 ms each time one loaded (#436).
        internal static List<float>[] Met(Vector3[] from, Vector3 down, Vector3[] points, int[] triangles, float within)
        {
            // Both seen along the rays, from the first one: flat, and small numbers.
            var side = Vector3.Cross(down, Mathf.Abs(down.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var other = Vector3.Cross(down, side);
            Vector2 Flat(Vector3 p) => new Vector2(Vector3.Dot(p - from[0], side), Vector3.Dot(p - from[0], other));
            var rays = System.Array.ConvertAll(from, Flat);
            var flat = System.Array.ConvertAll(points, Flat);
            var left = rays.Min(p => p.x) - FloorBeside;
            var right = rays.Max(p => p.x) + FloorBeside;
            var low = rays.Min(p => p.y) - FloorBeside;
            var high = rays.Max(p => p.y) + FloorBeside;
            var met = System.Array.ConvertAll(from, _ => new List<float>());
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var a = flat[triangles[t]];
                var b = flat[triangles[t + 1]];
                var c = flat[triangles[t + 2]];
                if (a.x < left && b.x < left && c.x < left || a.x > right && b.x > right && c.x > right
                    || a.y < low && b.y < low && c.y < low || a.y > high && b.y > high && c.y > high)
                    continue;
                var min = Vector2.Min(a, Vector2.Min(b, c)) - Vector2.one * FloorBeside;
                var max = Vector2.Max(a, Vector2.Max(b, c)) + Vector2.one * FloorBeside;
                for (var r = 0; r < rays.Length; r++)
                {
                    var ray = rays[r];
                    if (ray.x < min.x || ray.x > max.x || ray.y < min.y || ray.y > max.y)
                        continue;
                    if (Meets(from[r], down, points[triangles[t]], points[triangles[t + 1]], points[triangles[t + 2]], out var at) && at < within)
                        met[r].Add(at);
                }
            }
            return met;
        }

        private static bool Meets(Vector3 from, Vector3 along, Vector3 a, Vector3 b, Vector3 c, out float at)
        {
            at = 0f;
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(along, e2);
            var det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-12f)
                return false;
            var s = from - a;
            var u = Vector3.Dot(s, p) / det;
            if (u < 0f || u > 1f)
                return false;
            var q = Vector3.Cross(s, e1);
            var v = Vector3.Dot(along, q) / det;
            if (v < 0f || u + v > 1f)
                return false;
            at = Vector3.Dot(e2, q) / det;
            return at >= 0f;
        }
    }
}
