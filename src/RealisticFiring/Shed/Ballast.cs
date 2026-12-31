using DV;
using DV.Utils;
using HarmonyLib;
using UnityEngine;

namespace RealisticFiring.Shed
{
    // The Sawmill stall draws gravel but has no track collider. A loose
    // coupling can settle on the terrain underneath the visible surface.
    internal static class Ballast
    {
        // The game uses one profile for every generated bed, including
        // tracks whose own base type has a different shape.
        private static readonly System.Reflection.FieldInfo Profile =
            AccessTools.Field(typeof(RailwayMeshGenerator), "gravelShapePoints");

        internal static float Height(RailTrack track, Vector3 at)
        {
            if (track == null || !track.generateMeshes || track.generateColliders || !track.isActiveAndEnabled)
                return float.NegativeInfinity;
            var generator = SingletonBehaviour<RailwayMeshGenerator>.Instance;
            if (generator == null || !(Profile?.GetValue(generator) is Vector2[] profile) || profile.Length < 2)
                return float.NegativeInfinity;

            var points = track.GetKinkedPointSet()?.points;
            if (points == null || points.Length < 2)
                return float.NegativeInfinity;
            var origin = WorldMover.currentMove - at;
            var nearest = 0;
            var distance = float.PositiveInfinity;
            for (var i = 0; i < points.Length; i++)
            {
                var d = ((Vector3)points[i].position + origin).sqrMagnitude;
                if (d < distance)
                {
                    distance = d;
                    nearest = i;
                }
            }

            // Sweep the same two adjacent strips as the game's mesh job.
            // Work relative to the plug to keep the height test local.
            var height = float.NegativeInfinity;
            for (var i = Mathf.Max(0, nearest - 1); i <= nearest && i + 1 < points.Length; i++)
            {
                var a = points[i];
                var b = points[i + 1];
                var start = (Vector3)a.position + origin;
                var end = (Vector3)b.position + origin;
                var from = Quaternion.LookRotation(a.forward, a.up);
                var to = Quaternion.LookRotation(b.forward, b.up);
                var left = start + from * (Vector3)profile[0];
                var right = end + to * (Vector3)profile[0];
                for (var j = 1; j < profile.Length; j++)
                {
                    var nextLeft = start + from * (Vector3)profile[j];
                    var nextRight = end + to * (Vector3)profile[j];
                    height = Mathf.Max(height, Above(left, right, nextLeft));
                    height = Mathf.Max(height, Above(nextLeft, right, nextRight));
                    left = nextLeft;
                    right = nextRight;
                }
            }
            return at.y + height;
        }

        // Height at x = z = 0 by barycentric interpolation. Do not extend
        // the surface beyond the bed's shoulders or the end of the stall.
        internal static float Above(Vector3 a, Vector3 b, Vector3 c)
        {
            var u = b.x * c.z - b.z * c.x;
            var v = c.x * a.z - c.z * a.x;
            var w = a.x * b.z - a.z * b.x;
            var area = u + v + w;
            if (Mathf.Abs(area) < 1e-8f || u * area < 0f || v * area < 0f || w * area < 0f)
                return float.NegativeInfinity;
            return (u * a.y + v * b.y + w * c.y) / area;
        }
    }
}
