using System;
using System.IO;
using UnityEngine;
using Fitting = RealisticFiring.Visuals.S282CabFittingsModel.Fitting;

namespace RealisticFiring.Visuals
{
    /// <summary>Fittings measured on the 2901 and BR95 1.0.1 bundles. Their UVs use the S282 donor's atlas.</summary>
    internal static class SantaFeBr95Fittings
    {
        internal const string SantaFe = "A.T.&S.F. 2901-A";
        internal const string Br95 = "S2102-720";
        internal const string FileName = "SantaFeBr95Fittings.json";

        private static readonly Lazy<S282CabFittingsModel> Model = new Lazy<S282CabFittingsModel>(() =>
        {
            try
            {
                return S282CabFittingsModel.LoadFromFile(Path.Combine(Main.Mod.Path, FileName));
            }
            catch (Exception e)
            {
                Main.Mod.Logger.Warning($"2901 and BR95 fitting models unavailable ({e.Message}). Using plain controls.");
                return null;
            }
        });

        internal static Fitting Get(string key) =>
            Model.Value != null && Model.Value.Fittings.TryGetValue(key, out var fitting) ? fitting : null;

        // Own the LOD group under the assembly that owns the control, so a bench rebuild
        // or cab unload removes both together. Use the synchronized interior frame even at speed.
        internal static Transform Mount(TrainCar car, Transform parent, string key, Fitting fitting, Transform donor)
        {
            var frame = new GameObject(key).transform;
            frame.SetParent(parent, false);
            // The ashpan pull lives on the exterior, even when the cab is unloaded.
            var cab = key == "ashpan95" ? car.transform : CabFrame.Of(car);
            frame.SetPositionAndRotation(cab.TransformPoint(fitting.Origin), cab.rotation * fitting.Turn);
            fitting.AttachMeshes(frame.gameObject, frame, donor, key);
            return frame;
        }

        internal static void Label(Transform frame, Transform donor, S282CabFittingsModel.PlateAnchor plate)
        {
            var source = donor.Find(StokerCab.SourceValve)?.Find(StokerCab.SourceControl);
            if (source != null && plate != null)
                StokerCab.PlaceLabel(source, donor.Find(StokerCab.SourceLabel), frame, frame,
                    S282ManifoldModel.V(plate.At), plate.Text, plate.Scale);
        }
    }
}
