using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal sealed class S282ManifoldModel
    {
        internal const string ModelFile = "S282StokerManifold.json";
        internal const string OnePersonModelFile = "S282StokerManifoldOnePerson.json";
        internal const string Livery = "LocoS282A";

        public int Version { get; set; }
        public string Place { get; set; }

        /// <summary>
        /// The front face of the plate that closes the seat box, along the model's z (into the plate), or null where
        /// no plate is built (tools/stoker-manifold/build_model.py PANELS and WALL_Z).
        /// </summary>
        internal float? PlateFront => Place == "seatfront" ? 0.028f : (float?)null;

        /// <summary>The header's centre in the cab (interior frame), m, and its turn about up, degrees.</summary>
        public float[] PreviewSeat { get; set; }

        public float WheelScale { get; set; } = 1f;
        public Piece[] Meshes { get; set; }
        public ValveAnchor[] Valves { get; set; }
        public GaugeAnchor[] Gauges { get; set; }

        internal sealed class Piece
        {
            public string Name { get; set; }
            public string Material { get; set; }
            public int Lod { get; set; }
            public float[][] Vertices { get; set; }
            public float[][] Normals { get; set; }
            public float[][] Uv { get; set; }
            public int[] Triangles { get; set; }
        }

        /// <summary>A valve: its wheel's seat and the way its stem points out (the manifold's frame), and its plate's.</summary>
        internal sealed class ValveAnchor
        {
            public string Valve { get; set; }
            public float[] At { get; set; }
            public float[] Axis { get; set; }
            public float[] Label { get; set; }
            public float[] LabelFacing { get; set; }
            public float? WheelScale { get; set; }
        }

        internal sealed class GaugeAnchor
        {
            public string Reading { get; set; }
            public float[] At { get; set; }
            public float[] Normal { get; set; }
            public float Radius { get; set; }
        }

        private static S282ManifoldModel loadedTwoPerson;
        private static bool attemptedTwoPerson;
        private static S282ManifoldModel loadedOnePerson;
        private static bool attemptedOnePerson;

        /// <summary>The two-person model from the mod's folder, read once; false when missing or unusable.</summary>
        internal static bool TryLoad(out S282ManifoldModel model) => TryLoad(twoPerson: true, out model);

        /// <summary>The S282's modeled stoker manifold for the two-person or one-person cab, read once.</summary>
        internal static bool TryLoad(bool twoPerson, out S282ManifoldModel model)
        {
            ref var attempted = ref (twoPerson ? ref attemptedTwoPerson : ref attemptedOnePerson);
            ref var loaded = ref (twoPerson ? ref loadedTwoPerson : ref loadedOnePerson);
            if (!attempted)
            {
                attempted = true;
                var file = twoPerson ? ModelFile : OnePersonModelFile;
                var path = Path.Combine(Main.Mod.Path, file);
                try
                {
                    loaded = LoadFromFile(path);
                }
                catch (Exception e)
                {
                    Main.Mod.Logger.Warning($"S282 stoker manifold ({(twoPerson ? "two-person" : "one-person")}): the modeled one not used ({e.Message}); built from parts as before");
                }
            }
            model = loaded;
            return model != null;
        }

        /// <summary>Loads and validates a manifold JSON file directly (also used by offline adapter checks).</summary>
        internal static S282ManifoldModel LoadFromFile(string path)
        {
            if (!File.Exists(path))
                throw new FileNotFoundException("not in the mod's folder", path);
            if (new FileInfo(path).Length > 8 * 1024 * 1024)
                throw new InvalidDataException("the model file is too large");
            var data = JsonConvert.DeserializeObject<S282ManifoldModel>(File.ReadAllText(path));
            if (data == null)
                throw new InvalidDataException("empty manifold model");
            data.Validate();
            return data;
        }

        private void Validate()
        {
            if (PreviewSeat == null || PreviewSeat.Length != 4)
                throw new InvalidDataException("no seat");
            if (Meshes == null || !Meshes.Any(m => m.Lod == 0))
                throw new InvalidDataException("no mesh");
            foreach (var m in Meshes)
            {
                var n = m.Vertices?.Length ?? 0;
                if (n == 0 || m.Normals?.Length != n || m.Uv?.Length != n || m.Triangles == null || m.Triangles.Length % 3 != 0
                    || m.Triangles.Any(t => t < 0 || t >= n))
                    throw new InvalidDataException($"mesh '{m.Name}' LOD{m.Lod} is malformed");
            }
            if (Valves == null || Valves.Length == 0 || Valves.Any(v => v.At?.Length != 3 || v.Axis?.Length != 3 || v.Label?.Length != 3 || v.LabelFacing?.Length != 3))
                throw new InvalidDataException("valve anchors are malformed");
            if (Gauges != null && Gauges.Any(g => g.At?.Length != 3))
                throw new InvalidDataException("gauge anchors are malformed");
        }

        internal static Vector3 V(float[] v) => new Vector3(v[0], v[1], v[2]);

        /// <summary>The header's centre in the interior.</summary>
        internal Vector3 Origin => new Vector3(PreviewSeat[0], PreviewSeat[1], PreviewSeat[2]);

        /// <summary>The manifold's frame in the interior: x to the fireman's right, y up, z into its panel.</summary>
        internal Quaternion Turn
        {
            get
            {
                var yaw = PreviewSeat[3] * Mathf.Deg2Rad;
                return Quaternion.LookRotation(new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)), Vector3.up);
            }
        }

        /// <summary>A rotation whose z points along <paramref name="forward"/>, kept upright where it can be.</summary>
        internal static Quaternion Facing(Vector3 forward)
        {
            forward.Normalize();
            return Quaternion.LookRotation(forward, Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.99f ? Vector3.forward : Vector3.up);
        }

        private readonly Dictionary<int, Mesh> meshCache = new Dictionary<int, Mesh>();

        internal Mesh Mesh(int lod)
        {
            if (meshCache.TryGetValue(lod, out var cached) && cached != null)
                return cached;
            var p = Meshes.FirstOrDefault(m => m.Lod == lod);
            if (p == null)
                return null;
            var mesh = new Mesh { name = $"RealisticFiring S282 stoker manifold ({Place}) LOD{lod}" };
            if (p.Vertices.Length > 65000)
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = p.Vertices.Select(V).ToArray();
            mesh.normals = p.Normals.Select(V).ToArray();
            mesh.uv = p.Uv.Select(v => new Vector2(v[0], v[1])).ToArray();
            mesh.triangles = p.Triangles;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            meshCache[lod] = mesh;
            return mesh;
        }

        /// <summary>The plate under each valve, as the preview reads them.</summary>
        internal static readonly IReadOnlyDictionary<string, string> Plates = new Dictionary<string, string>
        {
            ["engine"] = "STOKER\nENGINE",
            ["master"] = "INTERMEDIATE\nJET",
            ["leftBack"] = "LEFT\nBACK",
            ["rightBack"] = "RIGHT\nBACK",
            ["leftFront"] = "LEFT\nFRONT",
            ["rightFront"] = "RIGHT\nFRONT",
            ["fines"] = "FINE\nCOAL",
        };

        /// <summary>The gauges in StokerGauges' order.</summary>
        internal static readonly string[] GaugeOrder = { "engine", "frontJets", "fines" };
    }
}
