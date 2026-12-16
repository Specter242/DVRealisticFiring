using System;
using System.IO;
using DV;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// BorING's narrow gauge castings, in the S282 fitting format and using the
    /// donor cab's atlas. Each stays with its own interior or exterior load.
    /// </summary>
    internal static class BoringCabFittings
    {
        internal const string FileName = "BoringCabFittings.json";
        internal const float PivotHeight = .15f;
        private static S282CabFittingsModel model;
        private static bool attempted;

        internal static bool TryGet(string livery, string part, out S282CabFittingsModel.Fitting fitting)
        {
            fitting = null;
            if (LocomotiveProfiles.For(livery)?.Cab.BoringDeckHeight == null)
                return false;
            if (!attempted)
            {
                attempted = true;
                try
                {
                    model = S282CabFittingsModel.LoadFromFile(Path.Combine(Main.Mod.Path, FileName));
                }
                catch (Exception e)
                {
                    Main.Mod.Logger.Warning($"{FileName} unavailable ({e.Message}), using plain controls");
                }
            }
            return model != null && model.Fittings.TryGetValue(part == "grate" ? part : livery + "/" + part, out fitting);
        }

        // All three use the blower's complete offset plate. The mesh includes
        // a tab for its 16.6 mm deep backing, even on the sloped grate stand.
        internal static void Mount(S282CabFittingsModel.Fitting fitting, Transform parent, Vector3 origin, Quaternion rotation)
        {
            if (!Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var source) || source.interiorPrefab == null)
                return;
            var donor = source.interiorPrefab.transform;
            var key = fitting.Meshes[0].Name;
            var frame = new GameObject(key.Replace('/', ' ')).transform;
            frame.SetParent(parent, false);
            frame.SetPositionAndRotation(origin, rotation);
            fitting.AttachMeshes(frame.gameObject, frame, donor, "BorING/" + key);
            var label = fitting.Plate;
            var facing = new GameObject("label frame").transform;
            facing.SetParent(frame, false);
            facing.localRotation = Quaternion.LookRotation(-S282ManifoldModel.V(label.Facing), Vector3.up);
            var control = donor.Find(StokerCab.SourceValve + "/" + StokerCab.SourceControl);
            if (control != null)
                StokerCab.PlaceLabel(control, donor.Find(StokerCab.SourceLabel), facing, frame,
                    S282ManifoldModel.V(label.At), label.Text, label.Scale);
        }
    }
}
