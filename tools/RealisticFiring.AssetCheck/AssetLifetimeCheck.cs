using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using RealisticFiring.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Compiled with the production PlumeAssets.cs in an isolated Unity project.
// No game launch, game assemblies, or desktop interaction is needed.
[InitializeOnLoad]
public static class AssetLifetimeCheck
{
    static AssetLifetimeCheck() => EditorApplication.playModeStateChanged += OnPlay;

    public static void Run()
    {
        SessionState.SetBool("RFAssetCheck", true);
        EditorApplication.isPlaying = true;
    }

    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("RFAssetCheck", false))
            return;
        SessionState.SetBool("RFAssetCheck", false);
        new GameObject("Asset lifetime check").AddComponent<AssetLifetimeRunner>();
    }
}

public sealed class AssetLifetimeRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        Object.DontDestroyOnLoad(gameObject);
        var check = Check();
        while (true)
        {
            object current;
            try
            {
                if (!check.MoveNext())
                    break;
                current = check.Current;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
                yield break;
            }
            yield return current;
        }
        Debug.Log("ALL ASSET LIFETIME CHECKS PASSED");
        EditorApplication.Exit(0);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
        Debug.Log("ASSET CHECK PASS: " + message);
    }

    private static void CheckOilCab()
    {
        var cab = new GameObject("S060 cab").transform;
        GameObject Part(string path)
        {
            var at = cab;
            foreach (var name in path.Split('/'))
            {
                var child = at.Find(name);
                if (child == null)
                {
                    child = new GameObject(name).transform;
                    child.SetParent(at, false);
                }
                at = child;
            }
            at.gameObject.AddComponent<MeshRenderer>();
            at.gameObject.AddComponent<BoxCollider>();
            return at.gameObject;
        }
        var keep = Part("Center/Brake");
        var removed = new[] { "Center/CoalDump/C_CoalDump/model", "Center/CoalDump/IA_CoalDump",
            "LocoS060_Interior_Labels/CoalDump/Label", "Center/FireboxDoor/C_FireboxHandle/model",
            "Center/FireboxDoor/FireboxDoorAnimated/s060_mech_firebox_01", "Center/FireboxDoor/IA_FireboxHandle",
            "Center/Firebox/C_FireboxHandle", "Center/Firebox/FireboxDoor_animated", "Center/Firebox/IA_FireboxHandle" }
            .Select(Part).ToArray();
        foreach (var part in removed.Where(p => p.name.StartsWith("IA_")))
            part.SetActive(false);
        CoalCabControls.Disable(cab);
        Require(removed.All(p => !p.GetComponent<Renderer>().enabled && !p.GetComponent<Collider>().enabled)
                && keep.GetComponent<Renderer>().enabled && keep.GetComponent<Collider>().enabled,
            "oil cabs disable the shaker, label, doors, linkage and inactive grips while leaving the brake alone");
        Object.Destroy(cab.gameObject);
    }

    private static IEnumerator Check()
    {
        CheckOilCab();
        var args = Environment.GetCommandLineArgs();
        var bundlePath = args[Array.IndexOf(args, "-fxBundle") + 1];
        RealisticFiring.Main.Mod.Path = Path.GetDirectoryName(bundlePath);
        var assets = Assets();
        Require(assets.All(a => a != null), "all production effects assets load");
        Require(!AssetBundle.GetAllLoadedAssetBundles().Any(b => b.name == "realisticfiring_fx"),
            "effects retain their objects without a loaded bundle handle");
        var materials = assets.OfType<GameObject>().SelectMany(p => p.GetComponentsInChildren<Renderer>(true))
            .SelectMany(r => r.sharedMaterials).Concat(assets.OfType<Material>()).Where(m => m != null).Distinct().ToArray();
        var textures = materials.SelectMany(m => m.GetTexturePropertyNames().Select(m.GetTexture)).Where(t => t != null).Distinct().ToArray();
        var shaders = materials.Select(m => m.shader).Distinct().ToArray();
        var puffs = materials.Where(m => m.HasProperty("_SixWay") && m.GetFloat("_SixWay") > 0.5f).ToArray();
        Require(puffs.Length > 0 && puffs.All(m => m.HasProperty("_PlumeLocalStrength") && m.GetFloat("_PlumeLocalStrength") == 0f),
            "six-way smoke accepts local light and starts unlit until the engine supplies it");
        Require(materials.Length > 0 && textures.Length > 0 && shaders.Length > 0,
            "bundle prefabs expose material, texture, and shader dependencies");

        // A dormant fire-iron template survives scenes and holds these assets.
        var iron = new GameObject("Persistent item template");
        iron.SetActive(false);
        Object.DontDestroyOnLoad(iron);
        iron.AddComponent<MeshRenderer>().sharedMaterial = (Material)assets[3];

        for (var reload = 0; reload < 3; reload++)
        {
            var scene = SceneManager.CreateScene("Loaded world " + reload);
            var effects = assets.OfType<GameObject>().Select(Object.Instantiate).ToArray();
            foreach (var effect in effects)
                SceneManager.MoveGameObjectToScene(effect, scene);
            AssetBundle.UnloadAllAssetBundles(true);
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            Require(effects.All(e => e == null), "world effects are destroyed on scene unload " + reload);
            Require(assets.All(a => a != null) && Assets().SequenceEqual(assets),
                "cached effects and icons survive global bundle and scene cleanup " + reload);
            Require(materials.All(m => m != null) && textures.All(t => t != null)
                    && shaders.All(s => s != null)
                    && iron.GetComponent<MeshRenderer>().sharedMaterial == assets[3],
                "dependencies and the persistent item's material survive cleanup " + reload);
            var nextWorld = Object.Instantiate(PlumeAssets.Prefab);
            Require(nextWorld.GetComponentsInChildren<ParticleSystem>(true).Length > 0,
                "custom particles instantiate on the next load " + reload);
            Object.Destroy(nextWorld);
            yield return null;
        }

        Object.DestroyImmediate(assets[0], true);
        Require(PlumeAssets.Prefab != null && PlumeAssets.Prefab != assets[0],
            "an explicitly destroyed cached prefab is loaded again");
        var oldJet = PlumeAssets.StokerJetMaterial;
        Object.DestroyImmediate(oldJet, true);
        Require(PlumeAssets.StokerJetMaterial != null && PlumeAssets.StokerJetMaterial != oldJet,
                "an explicitly destroyed cached stoker material is loaded again");
        Reset();
        RealisticFiring.Main.Mod.Path = Path.Combine(Path.GetTempPath(), "rf-missing-" + Guid.NewGuid());
        Require(Assets().All(a => a == null) && Assets().All(a => a == null),
            "a missing bundle leaves optional visuals unavailable without blocking loading");
    }

    private static Object[] Assets() => new Object[]
    {
        PlumeAssets.Prefab, PlumeAssets.OverflowPrefab, PlumeAssets.FireboxPrefab,
        PlumeAssets.FireIronMaterial, PlumeAssets.FireIronIcon, PlumeAssets.FireIronIconDropped,
        PlumeAssets.StokerJetMaterial,
        PlumeAssets.FireboxWallMaterial, PlumeAssets.FireboxVolumeMaterial, PlumeAssets.CoalLumpsMaterial,
        PlumeAssets.PlumeCompositeMaterial, PlumeAssets.PlumeDepthMaterial,
    };

    private static void Reset()
    {
        // The loaded assets and the loaded flag, not the fixed lists and the
        // starting fuel's map, which the loader clears and fills itself.
        foreach (var field in typeof(PlumeAssets).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
            if (!field.IsInitOnly && !field.IsLiteral)
                field.SetValue(null, field.FieldType == typeof(bool) ? (object)false : null);
    }
}

namespace RealisticFiring
{
    // Only the file location and logging boundary are substituted.
    internal static class Main
    {
        internal static readonly ModEntry Mod = new ModEntry();
    }

    internal sealed class ModEntry
    {
        internal string Path;
        internal readonly ModLogger Logger = new ModLogger();
    }

    internal sealed class ModLogger
    {
        internal void Log(string message) => Debug.Log(message);
        internal void Warning(string message) => Debug.LogWarning(message);
        internal void LogException(string message, Exception e) => Debug.LogWarning(message + ": " + e);
    }
}
