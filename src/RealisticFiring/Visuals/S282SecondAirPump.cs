using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Visuals
{
 internal static class S282SecondAirPump
    {
        internal const string Livery = "LocoS282A";
        internal const string ModelFile = "S282SecondAirPump.json";
        internal const string RootName = "[RealisticFiring second air pump]";
        private const string BodyPath = "LocoS282A_Body";
        private const string MaterialRenderer = "Static_LOD0/s282_locomotive_body";

        private static bool attempted;
        private static Mesh[] meshes;
        private static float nextCheck;
        private static int checkedVersion = -1;

        internal sealed class Model
        {
            public int Version { get; set; }
            public S282OilTenderData.Piece[] Meshes { get; set; }
        }

        /// <summary>Fits or takes off every loaded S282's second pump as its upgrade says; call every frame.</summary>
        internal static void EnsureFitted()
        {
            var changed = checkedVersion != Upgrades.Fittings.Version;
            if (!changed && Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + 1f;
            checkedVersion = Upgrades.Fittings.Version;
            var spawner = CarSpawner.Instance;
            if (spawner == null || spawner.AllCars == null)
                return;
            S282SecondAirPumpSound.Sweep();
            foreach (var car in spawner.AllCars)
            {
                if (car == null || car.carLivery == null || car.carLivery.id != Livery)
                    continue;
                var wanted = Upgrades.Fittings.HasS282SecondAirPump(car);
                FitSound(car, wanted);
                var body = car.transform.Find(BodyPath);
                if (body == null)
                    continue;
                var root = body.Find(RootName);
                if (wanted && root == null)
                {
                    Main.Mod.Logger.Log($"{car.ID}: {Fit(car, body)}");
                    Reseat(car);
                }
                else if (!wanted && root != null)
                {
                    Take(body, root);
                    Main.Mod.Logger.Log($"{car.ID}: the second air pump taken off");
                    Reseat(car);
                }
            }
        }

        // Its own sound, apart, so its failing leaves the pump. It runs on the stock pump's valve (#228), as its
        // sound, driven by the stock pump's readers, does.
        private static void FitSound(TrainCar car, bool fitted)
        {
            try
            {
                var line = S282SecondAirPumpSound.Ensure(car, fitted);
                if (line != null)
                    Main.Mod.Logger.Log($"{car.ID}: {line}");
            }
            catch (Exception e)
            {
                Main.Mod.Logger.LogException($"{car.ID}: the second air pump's sound", e);
            }
        }

        // The shed's blower connection, which the pump stands under, up the smokebox or back down.
        private static void Reseat(TrainCar car)
        {
            var line = Shed.ShedConnections.Reseat(car);
            if (line != null)
                Main.Mod.Logger.Log($"{car.ID}: {line}");
        }

        /// <summary>Reads and checks the model file; from any thread.</summary>
        internal static Model Read(string path)
        {
            if (!File.Exists(path)) throw new FileNotFoundException("no " + ModelFile + " beside the mod");
            if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new InvalidDataException("Model file is too large");
            var model = ModelFiles.Parse<Model>(path);
            if (model == null || model.Version != 1 || model.Meshes == null || model.Meshes.Length == 0)
                throw new InvalidDataException("Unknown second air pump model");
            foreach (var p in model.Meshes)
            {
                var n = p?.Vertices?.Length ?? 0;
                if (n == 0 || n > 20000 || p.Normals?.Length != n || p.Uv?.Length != n || p.Triangles == null
                    || p.Triangles.Length == 0 || p.Triangles.Length % 3 != 0 || p.Triangles.Any(i => i < 0 || i >= n)
                    || p.Lod < 0 || p.Lod > 3)
                    throw new InvalidDataException("Invalid second air pump mesh");
            }
            return model;
        }

        private static bool Load()
        {
            if (attempted)
                return meshes != null;
            attempted = true;
            try
            {
                var model = ModelFiles.Take(ModelFile, Read);
                meshes = new Mesh[4];
                foreach (var p in model.Meshes)
                {
                    var mesh = S282OilTender.Create(p);
                    mesh.name = $"S282 second air pump LOD{p.Lod}";
                    meshes[p.Lod] = mesh;
                }
                if (meshes[0] == null)
                    throw new InvalidDataException("The second air pump model has no full-detail level");
                return true;
            }
            catch (Exception e)
            {
                meshes = null;
                Main.Mod.Logger.Warning("S282 second air pump not drawn: " + e.Message);
                return false;
            }
        }

        private static string Fit(TrainCar car, Transform body)
        {
            if (!Load())
                return "the second air pump works, but its model didn't load: not drawn";
            var source = body.Find(MaterialRenderer)?.GetComponent<MeshRenderer>();
            if (source == null || source.sharedMaterial == null)
                return "the second air pump works, but the body's renderer changed: not drawn";
            var lodGroup = body.GetComponent<LODGroup>();
            var lods = lodGroup != null ? lodGroup.GetLODs() : null;
            var root = new GameObject(RootName).transform;
            root.SetParent(body, false);
            // The model is in the car's frame.
            root.SetPositionAndRotation(car.transform.position, car.transform.rotation);
            var added = 0;
            for (var lod = 0; lod < meshes.Length; lod++)
            {
                if (meshes[lod] == null)
                    continue;
                var go = new GameObject($"second air pump LOD{lod}");
                go.layer = body.gameObject.layer;
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = meshes[lod];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = source.sharedMaterial;
                renderer.shadowCastingMode = source.shadowCastingMode;
                renderer.receiveShadows = source.receiveShadows;
                renderer.lightProbeUsage = source.lightProbeUsage;
                renderer.reflectionProbeUsage = source.reflectionProbeUsage;
                renderer.probeAnchor = source.probeAnchor;
                if (lods != null && lod < lods.Length)
                    lods[lod].renderers = lods[lod].renderers.Concat(new Renderer[] { renderer }).ToArray();
                else if (lod > 0)
                    // No such level on this body: it would draw at every distance, over the nearer ones.
                    go.SetActive(false);
                added++;
            }
            if (lods != null)
            {
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();
            }
            return $"the second air pump fitted on the left under the smokebox ({added} detail levels)";
        }

        private static void Take(Transform body, Transform root)
        {
            var lodGroup = body.GetComponent<LODGroup>();
            if (lodGroup != null)
            {
                var mine = new HashSet<Renderer>(root.GetComponentsInChildren<Renderer>(true));
                var lods = lodGroup.GetLODs();
                for (var i = 0; i < lods.Length; i++)
                    lods[i].renderers = lods[i].renderers.Where(r => r != null && !mine.Contains(r)).ToArray();
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();
            }
            Object.Destroy(root.gameObject);
        }
    }
}
