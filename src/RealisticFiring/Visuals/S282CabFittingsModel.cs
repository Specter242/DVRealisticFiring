using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// Modeled S282 cab valve stands, globe valve bodies, steam piping, gauge brackets and
    /// nameplate mounts (tools/s282-cab-fittings/build_model.py writes S282CabFittings.json).
    /// Each named fitting is independent so upgrades (drifting valve, over-fire jets, feed pump,
    /// booster) can be fitted or removed without disturbing any other cab control.
    /// </summary>
    internal sealed class S282CabFittingsModel
    {
        internal const string ModelFile = "S282CabFittings.json";
        internal const string Livery = "LocoS282A";

        public int Version { get; set; }
        public Dictionary<string, Fitting> Fittings { get; set; }

        internal sealed class Fitting
        {
            /// <summary>Origin [x, y, z] in the S282 interior frame (m) and yaw around up (degrees).</summary>
            public float[] Seat { get; set; }
            public WheelAnchor Wheel { get; set; }
            public LatchAnchor Latch { get; set; }
            public GaugeAnchor Gauge { get; set; }
            public PlateAnchor Plate { get; set; }
            public PlateAnchor[] Plates { get; set; }
            public S282ManifoldModel.Piece[] Meshes { get; set; }

            internal Vector3 Origin => new Vector3(Seat[0], Seat[1], Seat[2]);

            internal Quaternion Turn
            {
                get
                {
                    var yaw = Seat[3] * Mathf.Deg2Rad;
                    return Quaternion.LookRotation(new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), Vector3.up);
                }
            }

            internal Mesh BuildMesh(string key, int lod)
            {
                var cacheKey = (key, lod);
                if (MeshCache.TryGetValue(cacheKey, out var cached) && cached != null)
                    return cached;
                var p = Meshes?.FirstOrDefault(m => m.Lod == lod);
                if (p == null)
                    return null;
                var mesh = new Mesh { name = $"RealisticFiring S282 fitting '{key}' LOD{lod}" };
                if (p.Vertices.Length > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.vertices = p.Vertices.Select(S282ManifoldModel.V).ToArray();
                mesh.normals = p.Normals.Select(S282ManifoldModel.V).ToArray();
                mesh.uv = p.Uv.Select(v => new Vector2(v[0], v[1])).ToArray();
                mesh.triangles = p.Triangles;
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                MeshCache[cacheKey] = mesh;
                return mesh;
            }

            internal void AttachMeshes(GameObject root, Transform frame, Transform interior, string key)
            {
                var material = ResolveInteriorMaterial(interior);
                var body = new GameObject("model");
                body.transform.SetParent(frame, false);
                var near = BuildMesh(key, 0);
                body.AddComponent<MeshFilter>().sharedMesh = near;
                var nearRenderer = body.AddComponent<MeshRenderer>();
                nearRenderer.sharedMaterial = material;
                var far = BuildMesh(key, 1);
                if (far != null)
                {
                    var lod1 = new GameObject("model LOD1");
                    lod1.transform.SetParent(frame, false);
                    lod1.AddComponent<MeshFilter>().sharedMesh = far;
                    var farRenderer = lod1.AddComponent<MeshRenderer>();
                    farRenderer.sharedMaterial = material;
                    var group = root.AddComponent<LODGroup>();
                    // Keep LOD1 visible down to 0 screen height so stands never cull while cloned wheels stay visible.
                    group.SetLODs(new[]
                    {
                        new LOD(0.08f, new Renderer[] { nearRenderer }),
                        new LOD(0f, new Renderer[] { farRenderer }),
                    });
                    group.RecalculateBounds();
                }
            }
        }

        internal sealed class WheelAnchor
        {
            public float[] At { get; set; }
            public float[] Axis { get; set; }
            public float Scale { get; set; } = 1f;
        }

        internal sealed class LatchAnchor
        {
            public float[] At { get; set; }
        }

        internal sealed class GaugeAnchor
        {
            public float[] At { get; set; }
            public float[] Normal { get; set; }
            public float Radius { get; set; }
        }

        internal sealed class PlateAnchor
        {
            public float[] At { get; set; }
            public float[] Facing { get; set; }
            public string Text { get; set; }
            public float Scale { get; set; } = 0.85f;
        }

        private static readonly Dictionary<(string key, int lod), Mesh> MeshCache = new Dictionary<(string, int), Mesh>();
        private static S282CabFittingsModel loaded;

        /// <summary>
        /// Resolves the S282 cab's active interior material, preferring painted variants (DVRTNew, MuseumNew, etc.)
        /// over any default-paint donor still present on a child mesh (matching S282InjectorCab paint handling).
        /// </summary>
        internal static Material ResolveInteriorMaterial(Transform interior, string name = "LocoS282A_Interior")
        {
            var mats = interior.GetComponentsInChildren<Renderer>(true)
                .SelectMany(r => r.sharedMaterials)
                .Where(m => m != null)
                .ToList();
            var picked = PickInteriorMaterialName(mats.Select(m => m.name), name);
            return picked == null ? null : mats.FirstOrDefault(m => m.name == picked);
        }

        internal static string PickInteriorMaterialName(IEnumerable<string> materialNames, string name = "LocoS282A_Interior")
        {
            var list = materialNames?.Where(n => !string.IsNullOrEmpty(n)).ToList();
            if (list == null || list.Count == 0)
                return null;
            return list.FirstOrDefault(n => S282InjectorCab.Painted(n, name) && !S282InjectorCab.Named(n, name))
                ?? list.FirstOrDefault(n => S282InjectorCab.Named(n, name));
        }
        private static bool attempted;

        /// <summary>Reads S282CabFittings.json once from the mod folder; false (with a one-time warning) if missing or invalid.</summary>
        internal static bool TryLoad(out S282CabFittingsModel model)
        {
            if (!attempted)
            {
                attempted = true;
                var path = Path.Combine(Main.Mod.Path, ModelFile);
                try
                {
                    loaded = LoadFromFile(path);
                }
                catch (Exception e)
                {
                    Main.Mod.Logger.Warning($"S282 cab fittings: modeled stands not used ({e.Message}); falling back to plain controls");
                }
            }
            model = loaded;
            return model != null;
        }

        internal static bool TryGet(string key, out Fitting fitting)
        {
            fitting = null;
            return TryLoad(out var model) && model.Fittings != null && model.Fittings.TryGetValue(key, out fitting) && fitting != null;
        }

        /// <summary>Loads and validates a fittings JSON file directly (also used by offline adapter checks).</summary>
        internal static S282CabFittingsModel LoadFromFile(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("not in the mod's folder", path);
            if (new FileInfo(path).Length > 12 * 1024 * 1024)
                throw new InvalidDataException("the fittings model file is too large");
            var data = JsonConvert.DeserializeObject<S282CabFittingsModel>(File.ReadAllText(path));
            if (data == null)
                throw new InvalidDataException("empty fittings model");
            data.Validate();
            return data;
        }

        private void Validate()
        {
            if (Fittings == null || Fittings.Count == 0)
                throw new InvalidDataException("no fittings");
            foreach (var pair in Fittings)
            {
                var key = pair.Key;
                var f = pair.Value ?? throw new InvalidDataException($"fitting '{key}' is null");
                if (f.Seat == null || f.Seat.Length != 4)
                    throw new InvalidDataException($"fitting '{key}' has no seat");
                if (f.Meshes == null || !f.Meshes.Any(m => m.Lod == 0))
                    throw new InvalidDataException($"fitting '{key}' has no LOD0 mesh");
                foreach (var m in f.Meshes)
                {
                    var n = m.Vertices?.Length ?? 0;
                    if (n == 0 || m.Normals?.Length != n || m.Uv?.Length != n || m.Triangles == null || m.Triangles.Length % 3 != 0
                        || m.Triangles.Any(t => t < 0 || t >= n))
                        throw new InvalidDataException($"fitting '{key}' mesh '{m.Name}' LOD{m.Lod} is malformed");
                }
                if (f.Wheel != null && (f.Wheel.At?.Length != 3 || f.Wheel.Axis?.Length != 3))
                    throw new InvalidDataException($"fitting '{key}' wheel anchor is malformed");
                if (f.Latch != null && f.Latch.At?.Length != 3)
                    throw new InvalidDataException($"fitting '{key}' latch anchor is malformed");
                if (f.Gauge != null && (f.Gauge.At?.Length != 3 || f.Gauge.Normal?.Length != 3))
                    throw new InvalidDataException($"fitting '{key}' gauge anchor is malformed");
                if (f.Plate != null && (f.Plate.At?.Length != 3 || f.Plate.Facing?.Length != 3))
                    throw new InvalidDataException($"fitting '{key}' plate anchor is malformed");
                if (f.Plates != null && f.Plates.Any(p => p == null || p.At?.Length != 3 || p.Facing?.Length != 3))
                    throw new InvalidDataException($"fitting '{key}' plates array is malformed");
            }
        }
    }
}
