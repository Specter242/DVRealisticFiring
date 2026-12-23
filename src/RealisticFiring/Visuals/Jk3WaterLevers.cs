using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring.Visuals
{
    /// <summary>Turn the JK3 1.0.1 inlet handles on their own spindles, retaining the cab material.</summary>
    internal static class Jk3WaterLevers
    {
        internal const string Livery = "Jk3A";

        // Static/Things is GPU-only. Read the maker's installed mesh once per
        // session, leaving the original fittings in place until all three
        // pieces are ready. No geometry is distributed with the mod.
        private const int VertexCount = 50755;
        internal const int TriangleCount = 55166;
        private const int Stride = 32;
        private static AssetBundleRecompressOperation loading;
        private static Mesh fittings, leftHandle, rightHandle;

        internal static void Attach(Transform root, Transform left, Transform right)
        {
            var filter = root.parent.Find("Static/Things")?.GetComponent<MeshFilter>();
            var renderer = filter != null ? filter.GetComponent<MeshRenderer>() : null;
            var source = filter != null ? filter.sharedMesh : null;
            if (source == null || source.name != "default" || source.vertexCount != VertexCount
                || source.subMeshCount != 1 || source.GetIndexCount(0) != 3 * TriangleCount
                || renderer == null || renderer.sharedMaterials.Length != 1)
            {
                Main.Mod.Logger.Warning("JK3 cab mesh changed. Working the water levers in place.");
                return;
            }

            // Capture the shut pose before the feeder restores a saved opening.
            Transform Seat(Transform control)
            {
                var piece = new GameObject("water lever").transform;
                piece.SetParent(filter.transform, false);
                piece.SetParent(control, true);
                piece.gameObject.layer = filter.gameObject.layer;
                return piece;
            }
            var leftSeat = Seat(left);
            var rightSeat = Seat(right);

            void Install()
            {
                if (root == null || leftSeat == null || rightSeat == null || filter == null || filter.sharedMesh != source
                    || renderer == null || fittings == null || leftHandle == null || rightHandle == null)
                    return;
                void Mount(Transform piece, Mesh mesh)
                {
                    piece.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var drawn = piece.gameObject.AddComponent<MeshRenderer>();
                    drawn.sharedMaterial = renderer.sharedMaterial;
                    piece.parent.GetComponent<HighlightTag>()?.renderers?.Add(drawn);
                }
                Mount(leftSeat, leftHandle);
                Mount(rightSeat, rightHandle);
                var lifetime = root.gameObject.AddComponent<S282InjectorLifetime>();
                lifetime.Cuts.Add((filter, source, fittings));
                lifetime.ApplyCuts();
            }

            if (loading == null && (fittings == null || leftHandle == null || rightHandle == null))
                Load();
            if (loading == null)
                Install();
            else
                loading.completed += _ => Install();
        }

        private static void Load()
        {
            var path = Path.Combine(Path.GetTempPath(), "rf-jk3-" + Guid.NewGuid().ToString("N"));
            try
            {
                var mod = UnityModManager.FindMod("Jk3");
                if (mod == null || mod.Info.Version != "1.0.1")
                    throw new InvalidDataException("Unknown JK3 bundle version");
                loading = AssetBundle.RecompressAssetBundleAsync(Path.Combine(mod.Path, "ccl_bundle"), path,
                    BuildCompression.UncompressedRuntime);
                loading.completed += _ =>
                {
                    try
                    {
                        if (!loading.success)
                            throw new IOException(loading.humanReadableResult);
                        using (var data = new BinaryReader(File.OpenRead(path)))
                        {
                            // UnityFS 7 runtime layout, 64-byte header, directory at end.
                            var indices = Read(data, 1454320, TriangleCount * 6,
                                "7a79e97ab87e3fd05c1a7bd5bda7331f1a4e6e82d95488015a571608d702c686");
                            var vertices = Read(data, 14343352, VertexCount * Stride,
                                "53c40045117ce74c303d4ee4d197d91200463ab80205ab1709a67625cbb5e9d9");
                            var parts = Split(indices);
                            leftHandle = Build("left water lever", vertices, parts.Left);
                            rightHandle = Build("right water lever", vertices, parts.Right);
                            fittings = Build("fixed fittings", vertices, parts.Fixed);
                        }
                    }
                    catch (Exception e) { Warn(e); }
                    finally
                    {
                        loading = null;
                        try { File.Delete(path); }
                        catch (Exception e) { Main.Mod.Logger.Warning($"JK3 temporary file cleanup: {e.Message}"); }
                    }
                };
            }
            catch (Exception e) { Warn(e); }
        }

        private static void Warn(Exception e) =>
            Main.Mod.Logger.Warning($"Working the JK3 water levers in place: {e.Message}");

        private static byte[] Read(BinaryReader data, int offset, int count, string expected)
        {
            data.BaseStream.Position = 64 + offset;
            var bytes = data.ReadBytes(count);
            using (var sha = SHA256.Create())
                if (bytes.Length != count || BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != expected)
                    throw new InvalidDataException($"JK3 cab mesh changed at {offset}");
            return bytes;
        }

        // Triangle runs of the two connected handles, in index-buffer order.
        // Each handle has 364 triangles. All gaps stay on the cab.
        internal static (List<int> Fixed, List<int> Left, List<int> Right) Split(byte[] indices)
        {
            var rest = new List<int>(TriangleCount * 3);
            var left = new List<int>(364 * 3);
            var right = new List<int>(364 * 3);
            int next = 0;
            void Take(int end, List<int> list)
            {
                while (next < end * 3)
                    list.Add(BitConverter.ToUInt16(indices, 2 * next++));
            }
            void Pair(int start, int other, int count)
            {
                Take(start, rest);
                Take(start + count, right);
                Take(other, rest);
                Take(other + count, left);
            }
            Pair(29831, 30167, 320);
            Pair(44162, 44170, 8);
            Pair(46296, 46308, 12);
            Pair(51602, 51626, 24);
            Take(TriangleCount, rest);
            return (rest, left, right);
        }

        private static Mesh Build(string name, byte[] vertices, List<int> triangles)
        {
            // Preserve the original shading and UVs. Use Unity's standard mesh
            // channels so it also computes bounds for each moving handle.
            var map = new Dictionary<int, int>();
            for (var i = 0; i < triangles.Count; i++)
            {
                var index = triangles[i];
                if (!map.TryGetValue(index, out var target))
                {
                    target = map.Count;
                    map.Add(index, target);
                }
                triangles[i] = target;
            }

            var positions = new Vector3[map.Count];
            var normals = new Vector3[map.Count];
            var tangents = new Vector4[map.Count];
            var uv = new Vector2[map.Count];
            float Half(int offset) => Mathf.HalfToFloat(BitConverter.ToUInt16(vertices, offset));
            foreach (var pair in map)
            {
                int start = pair.Key * Stride, i = pair.Value;
                positions[i] = new Vector3(BitConverter.ToSingle(vertices, start),
                    BitConverter.ToSingle(vertices, start + 4), BitConverter.ToSingle(vertices, start + 8));
                normals[i] = new Vector3(Half(start + 12), Half(start + 14), Half(start + 16));
                tangents[i] = new Vector4(Half(start + 20), Half(start + 22), Half(start + 24), Half(start + 26));
                uv[i] = new Vector2(Half(start + 28), Half(start + 30));
            }
            var mesh = new Mesh
            {
                name = "JK3 " + name, vertices = positions, normals = normals, tangents = tangents, uv = uv,
            };
            mesh.SetTriangles(triangles, 0);
            if (mesh.bounds.size.sqrMagnitude == 0f)
            {
                UnityEngine.Object.Destroy(mesh);
                throw new InvalidDataException($"Empty bounds for {name}");
            }
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
