using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Visuals
{
 internal sealed class S282GaugePlumbing : MonoBehaviour
    {
        private const string ThingsPath = "Static/Things";

        // Where the stock gauge's plumbing lies in the car's frame, m (dumped from the S282's cab, 2026-12-09): eight
        // pieces of 857 triangles, the feed pipe (415) down from the roof, its collar and nut at the gauge's top, the
        // elbow and nuts behind it, and the stand (144) on the shelf bar. The roof flange (above y 3.50) and the shelf
        // bar (below y 2.835) stay.
        private static readonly Vector3 BoxMin = new Vector3(0.04f, 2.835f, 0.01f);
        private static readonly Vector3 BoxMax = new Vector3(0.16f, 3.50f, 0.26f);
        private const int ExpectedPieces = 8;
        private const int ExpectedTriangles = 857;

        // The feed pipe: its foot (to y 3.06) moves with the gauge, its run eases back to stock by y 3.35, below the
        // bend to the roof.
        private const float PipeFoot = 3.06f;
        private const float PipeHeld = 3.35f;

        // Each warped copy, and the mesh it was made from, so other cuts of the same mesh (the injector's) can find the
        // stock one under it.
        private static readonly Dictionary<Mesh, Mesh> sources = new Dictionary<Mesh, Mesh>();

        private TrainCar car;
        private Transform interior;
        private MeshFilter filter;
        private Mesh source;
        private Mesh warped;
        private Vector3 pivot;
        private Vector3 to;
        private Quaternion turn;

        /// <summary>The mesh <paramref name="mesh"/> was warped from, or itself when it is not a warped copy.</summary>
        internal static Mesh Unwarped(Mesh mesh)
        {
            mesh = SpeedometerCab.Original(mesh);
            return mesh != null && sources.TryGetValue(mesh, out var from) ? from : mesh;
        }

        /// <summary>
        /// Carries the plumbing with the gauge moved from <paramref name="stockPivot"/> to <paramref name="movedTo"/>,
        /// turned <paramref name="turnDegrees"/> about the cab's up (the cab interior's frame, m). Returns a line for the log.
        /// </summary>
        internal static string Fit(TrainCar car, Transform interior, GameObject root, Vector3 stockPivot, Vector3 movedTo, float turnDegrees)
        {
            var filter = interior.Find(ThingsPath)?.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
                return "gauge plumbing left: no cab mesh";
            var plumbing = root.AddComponent<S282GaugePlumbing>();
            plumbing.car = car;
            plumbing.interior = interior;
            plumbing.filter = filter;
            plumbing.pivot = stockPivot;
            plumbing.to = movedTo;
            plumbing.turn = Quaternion.AngleAxis(turnDegrees, Vector3.up);
            var note = plumbing.Warp();
            if (note != null)
                Object.Destroy(plumbing);
            return note ?? "the gauge's pipe, nuts and stand carried with it";
        }

        /// <summary>Warps the cab mesh again if something else (the injector's cut) replaced it; call while fitted.</summary>
        internal void Keep()
        {
            if (filter == null || SpeedometerCab.Original(filter.sharedMesh) == warped)
                return;
            var note = Warp();
            if (note != null)
                Main.Mod.Logger.Log($"{car?.ID}: {note}");
        }

        /// <summary>Puts the cab's own mesh back, if it is still this copy.</summary>
        internal void PutBack()
        {
            if (filter != null && warped != null && SpeedometerCab.Original(filter.sharedMesh) == warped)
                filter.sharedMesh = source;
            Forget();
        }

        private void OnDestroy() => PutBack();

        private void Forget()
        {
            if (warped == null)
                return;
            sources.Remove(warped);
            Object.Destroy(warped);
            warped = null;
        }

        // A null on success, or why the plumbing was left.
        private string Warp()
        {
            var current = SpeedometerCab.Original(filter.sharedMesh);
            var readable = current.isReadable ? current : Readable(current);
            if (readable == null)
                return "gauge plumbing left: the cab mesh can't be read";

            // The mesh's vertices in the cab's frame: the car's at rest, but a frame apart from it while the car moves
            // (CabFrame); measured in the car's, a moving engine's pipe fell outside its box (job 4553).
            var toCar = interior.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var fromCar = toCar.inverse;
            var vertices = readable.vertices;
            var normals = readable.normals;
            var local = vertices.Select(v => toCar.MultiplyPoint3x4(v)).ToArray();

            // Its pieces: vertices joined by triangles or by sharing a place.
            var parent = Enumerable.Range(0, vertices.Length).ToArray();
            int Find(int i)
            {
                while (parent[i] != i)
                    i = parent[i] = parent[parent[i]];
                return i;
            }
            void Join(int a, int b) => parent[Find(a)] = Find(b);
            var places = new Dictionary<Vector3Int, int>();
            for (var i = 0; i < local.Length; i++)
            {
                var key = Vector3Int.RoundToInt(local[i] * 10000f);
                if (places.TryGetValue(key, out var first))
                    Join(i, first);
                else
                    places[key] = i;
            }
            var triangleCount = new Dictionary<int, int>();
            for (var s = 0; s < readable.subMeshCount; s++)
            {
                var triangles = readable.GetTriangles(s);
                for (var t = 0; t < triangles.Length; t += 3)
                {
                    Join(triangles[t], triangles[t + 1]);
                    Join(triangles[t + 1], triangles[t + 2]);
                }
            }
            for (var s = 0; s < readable.subMeshCount; s++)
            {
                var triangles = readable.GetTriangles(s);
                for (var t = 0; t < triangles.Length; t += 3)
                {
                    var piece = Find(triangles[t]);
                    triangleCount[piece] = triangleCount.TryGetValue(piece, out var n) ? n + 1 : 1;
                }
            }
            var low = new Dictionary<int, Vector3>();
            var high = new Dictionary<int, Vector3>();
            for (var i = 0; i < local.Length; i++)
            {
                var piece = Find(i);
                low[piece] = low.TryGetValue(piece, out var l) ? Vector3.Min(l, local[i]) : local[i];
                high[piece] = high.TryGetValue(piece, out var h) ? Vector3.Max(h, local[i]) : local[i];
            }
            bool Inside(int piece) => triangleCount.ContainsKey(piece)
                && low[piece].x >= BoxMin.x && low[piece].y >= BoxMin.y && low[piece].z >= BoxMin.z
                && high[piece].x <= BoxMax.x && high[piece].y <= BoxMax.y && high[piece].z <= BoxMax.z;
            var pieces = low.Keys.Where(Inside).ToList();
            var count = pieces.Sum(p => triangleCount[p]);
            if (pieces.Count != ExpectedPieces || count != ExpectedTriangles)
                return $"gauge plumbing left: found {pieces.Count} pieces of {count} triangles, not {ExpectedPieces} of {ExpectedTriangles}";
            // The feed pipe reaches highest; the stand lowest.
            var pipe = pieces.OrderByDescending(p => high[p].y).First();
            var stand = pieces.OrderBy(p => low[p].y).First();
            var standLow = low[stand].y;
            var standHigh = high[stand].y;
            var lift = to.y - pivot.y;

            var moved = (Vector3[])vertices.Clone();
            var turnedNormals = normals != null && normals.Length == vertices.Length ? (Vector3[])normals.Clone() : null;
            var set = new HashSet<int>(pieces);
            for (var i = 0; i < local.Length; i++)
            {
                var piece = Find(i);
                if (!set.Contains(piece))
                    continue;
                var p = local[i];
                var rigid = to + turn * (p - pivot);
                Vector3 now;
                var spin = turn;
                if (piece == pipe)
                {
                    var w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(PipeFoot, PipeHeld, p.y));
                    now = Vector3.Lerp(p, rigid, w);
                    spin = Quaternion.Slerp(Quaternion.identity, turn, w);
                }
                else if (piece == stand)
                {
                    // Turned with the gauge, its foot left on the shelf bar.
                    var up = Mathf.InverseLerp(standLow, standHigh, p.y);
                    now = new Vector3(rigid.x, p.y + lift * up, rigid.z);
                }
                else
                {
                    now = rigid;
                }
                moved[i] = fromCar.MultiplyPoint3x4(now);
                if (turnedNormals != null)
                    turnedNormals[i] = fromCar.MultiplyVector(spin * toCar.MultiplyVector(normals[i])).normalized;
            }

            var copy = Object.Instantiate(readable);
            copy.name = readable.name;
            copy.vertices = moved;
            if (turnedNormals != null)
                copy.normals = turnedNormals;
            copy.RecalculateBounds();
            Forget();
            source = current;
            warped = copy;
            sources[copy] = current;
            filter.sharedMesh = copy;
            return null;
        }

        // A readable copy of the stock mesh, as the injector finds one.
        private Mesh Readable(Mesh mesh) =>
            car.GetComponentsInChildren<MeshFilter>(true).Concat(car.loadedInterior != null
                    ? car.loadedInterior.GetComponentsInChildren<MeshFilter>(true) : Enumerable.Empty<MeshFilter>())
                .Select(f => f.sharedMesh)
                .FirstOrDefault(m => m != null && m.isReadable && m.name == mesh.name && m.vertexCount == mesh.vertexCount
                                     && m.subMeshCount == mesh.subMeshCount);
    }
}
