using System;
using System.Collections.Generic;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Upgrades;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>The stock speedometer needle moves independently. Its face, case, drive cable
    /// and mount share meshes with other instruments and the cab itself.</summary>
    internal sealed class SpeedometerCab : MonoBehaviour
    {
        // Per-locomotive mesh paths and cut ranges live in LocomotiveProfiles (Cab.Speedometer).
        // Close the cable slot on top, underneath and along the outside edge. Reusing
        // the shelf vertices keeps the original paint, UVs, normals and thickness.
        private static readonly int[] Shelf =
        {
            38481, 38479, 38489, 38481, 38489, 38484,
            38513, 38515, 38520, 38513, 38520, 38517,
            38536, 38535, 38571, 38536, 38571, 38570,
        };

        private static readonly Dictionary<Mesh, Mesh> Sources = new Dictionary<Mesh, Mesh>();
        internal static Mesh Original(Mesh mesh) => mesh != null && Sources.TryGetValue(mesh, out var source) ? source : mesh;

        private TrainCar car;
        private SpeedometerCabSpec spec;
        private MeshFilter cab, dial, glass;
        private Mesh bareCab, bareDial, bareGlass;
        private GameObject needle, label;
        private Transform indicator;
#if !PUBLIC_RELEASE
        private MeshRenderer hiddenFace;
        private int indicatorChildren = -1;
#endif
        private bool needleActive, labelActive;
        private int version = -1;
        private float nextCheck;

        internal static void Attach(TrainCar car, Transform interior)
        {
            if (interior == null || car.carLivery == null || !UpgradeKeys.Allows(car.carLivery.id, UpgradeMask.Speedometer)
                || interior.GetComponent<SpeedometerCab>() != null
                || !(LocomotiveProfiles.For(car)?.Cab.Speedometer is SpeedometerCabSpec spec))
                return;
            var view = interior.gameObject.AddComponent<SpeedometerCab>();
            view.car = car;
            view.spec = spec;
            view.cab = interior.Find(spec.CabPath)?.GetComponent<MeshFilter>();
            view.dial = interior.Find(spec.DialPath)?.GetComponent<MeshFilter>();
            view.glass = FindGlass(car);
            view.indicator = interior.Find("Indicators/I_Speedometer");
            view.needle = view.indicator?.Find("pivot/" + spec.NeedleName)?.gameObject;
            view.label = interior.Find(spec.LabelPath)?.gameObject;
        }

        internal static MeshFilter FindGlass(TrainCar car)
        {
            var name = LocomotiveProfiles.For(car)?.Cab.Speedometer?.GlassName;
            if (name == null)
                return null;
            foreach (var filter in car.GetComponentsInChildren<MeshFilter>(true))
                if (filter.name == name)
                    return filter;
            return null;
        }

        // Run after the injector and two-person cab have installed their own meshes.
        private void LateUpdate()
        {
#if !PUBLIC_RELEASE
            // MurphyImperial attaches a separate MPH face beside the pivot, sometimes
            // after Fire.Start. Leave its activation and map/unit switches to Murphy.
            if (bareDial != null && indicator != null && indicator.childCount != indicatorChildren)
                HideImperialFace();
#endif
            if (car == null || (version == Fittings.Version && Time.unscaledTime < nextCheck
                && (bareCab == null || (cab != null && cab.sharedMesh == bareCab && dial != null && dial.sharedMesh == bareDial))))
                return;
            try
            {
                version = Fittings.Version;
                nextCheck = Time.unscaledTime + 1f;
                if (Fittings.HasSpeedometer(car))
                {
                    Restore();
                    return;
                }
                if (cab == null || dial == null || needle == null || label == null)
                    throw new InvalidOperationException("stock speedometer parts missing");
                if (bareCab != null && cab.sharedMesh == bareCab && dial.sharedMesh == bareDial)
                    return;
                Restore();
                // Prepare both before changing either. Leave a complete gauge on unknown cabs.
                needleActive = needle.activeSelf;
                labelActive = label.activeSelf;
                bareCab = Cut(cab, spec.Cab.VertexCount, spec.Cab.ExpectedRemoved, spec.Cab.Ranges, spec.Cab.CloseShelf);
                bareDial = Cut(dial, spec.Dial.VertexCount, spec.Dial.ExpectedRemoved, spec.Dial.Ranges);
                if (glass != null)
                    bareGlass = Cut(glass, spec.Glass.VertexCount, spec.Glass.ExpectedRemoved, spec.Glass.Ranges);
                cab.sharedMesh = bareCab;
                dial.sharedMesh = bareDial;
                if (bareGlass != null) glass.sharedMesh = bareGlass;
                needle.SetActive(false);
                label.SetActive(false);
#if !PUBLIC_RELEASE
                HideImperialFace();
#endif
            }
            catch (Exception e)
            {
                Restore();
                enabled = false;
                Main.Mod?.Logger.Warning($"{car.ID}: keeping the stock speedometer: {e.Message}");
            }
        }

        private static Mesh Cut(MeshFilter filter, int count, int expected, (int, int)[] ranges, bool shelf = false)
        {
            var source = filter.sharedMesh;
            if (source == null || !source.isReadable || source.vertexCount != count || source.subMeshCount != 1)
                throw new InvalidOperationException($"unrecognized or unreadable {filter.name}");
            var remove = new bool[count];
            foreach (var (first, last) in ranges)
                for (var i = first; i <= last; i++)
                    remove[i] = true;
            var indices = source.GetTriangles(0);
            var kept = new List<int>(indices.Length);
            var removed = 0;
            for (var i = 0; i < indices.Length; i += 3)
            {
                var a = indices[i];
                var b = indices[i + 1];
                var c = indices[i + 2];
                if (remove[a] != remove[b] || remove[a] != remove[c])
                    throw new InvalidOperationException($"changed topology in {filter.name}");
                if (remove[a]) { removed++; continue; }
                kept.Add(a);
                kept.Add(b);
                kept.Add(c);
            }
            if (removed != expected)
                throw new InvalidOperationException($"changed speedometer in {filter.name}");
            if (shelf) kept.AddRange(Shelf);
            var copy = Instantiate(source);
            Sources.Add(copy, source);
            try
            {
                if (shelf)
                {
                    // The slot in the paint atlas contains unrelated metalwork. Use the
                    // continuous inboard portion of each shelf island across its full width.
                    var uv = copy.uv;
                    for (var i = 38465; i <= 38509; i++)
                        uv[i].x = Mathf.LerpUnclamped(uv[38466].x, uv[i].x, 0.75f);
                    for (var i = 38510; i <= 38579; i++)
                        uv[i].x = Mathf.LerpUnclamped(uv[38512].x, uv[i].x, 0.75f);
                    copy.uv = uv;
                }
                copy.SetTriangles(kept, 0, false);
                return copy;
            }
            catch
            {
                Sources.Remove(copy);
                Destroy(copy);
                throw;
            }
        }

#if !PUBLIC_RELEASE
        private void HideImperialFace()
        {
            indicatorChildren = indicator.childCount;
            var face = indicator.Find("MurphyImperialDial_Speedometer")?.GetComponent<MeshRenderer>();
            if (face == null || face.forceRenderingOff) return;
            face.forceRenderingOff = true;
            hiddenFace = face;
        }
#endif

        private void Restore()
        {
#if !PUBLIC_RELEASE
            if (hiddenFace != null) hiddenFace.forceRenderingOff = false;
            hiddenFace = null;
            indicatorChildren = -1;
#endif
            if (bareDial != null)
            {
                if (needle != null) needle.SetActive(needleActive);
                if (label != null) label.SetActive(labelActive);
            }
            Release(glass, ref bareGlass);
            Release(cab, ref bareCab);
            Release(dial, ref bareDial);
        }

        private static void Release(MeshFilter filter, ref Mesh copy)
        {
            if (copy == null) return;
            if (filter != null && filter.sharedMesh == copy) filter.sharedMesh = Original(copy);
            Sources.Remove(copy);
            Destroy(copy);
            copy = null;
        }

        private void OnDestroy() => Restore();
    }
}
