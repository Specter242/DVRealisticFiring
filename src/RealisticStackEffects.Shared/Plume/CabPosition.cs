using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
    // Both plume renderers must use the same moved cab as the firing controls.
    // Read the loaded interior first. Outside its streaming range the cab
    // teleport point still follows changes to the wheel arrangement.
    internal static class CabPosition
    {
        private const string CabPoint = "[cab]";

        private sealed class Holder
        {
            public Transform CabPoint;
        }

        private static readonly ConditionalWeakTable<TrainCar, Holder> Holders = new ConditionalWeakTable<TrainCar, Holder>();
        private static readonly Dictionary<string, Vector3?> PrefabCabPoints = new Dictionary<string, Vector3?>();

        internal static Vector3 Shift(TrainCar car)
        {
            if (car == null || car.interior == null || car.carLivery == null)
                return Vector3.zero;
            var loaded = car.loadedInterior != null && car.loadedInterior.transform.parent == car.interior ? car.loadedInterior.transform : null;
            var prefab = car.carLivery.interiorPrefab != null ? car.carLivery.interiorPrefab.transform : null;
            (float, float, float)? cabPoint = null, cabPointPrefab = null;
            if (loaded == null || prefab == null)
            {
                var holder = Holders.GetValue(car, _ => new Holder());
                if (holder.CabPoint == null || holder.CabPoint.parent != car.interior)
                    holder.CabPoint = car.interior.Find(CabPoint);
                if (holder.CabPoint != null)
                    cabPoint = T(holder.CabPoint.localPosition);
                if (PrefabCabPoint(car.carLivery) is Vector3 stock)
                    cabPointPrefab = T(stock);
            }
            var shift = CabDisplacement.Of(loaded != null ? T(loaded.localPosition) : ((float, float, float)?)null,
                prefab != null ? T(prefab.localPosition) : ((float, float, float)?)null, cabPoint, cabPointPrefab);
            return new Vector3(shift.X, shift.Y, shift.Z);
        }

        private static (float, float, float) T(Vector3 v) => (v.x, v.y, v.z);

        private static Vector3? PrefabCabPoint(DV.ThingTypes.TrainCarLivery livery)
        {
            if (PrefabCabPoints.TryGetValue(livery.id, out var known))
                return known;
            var point = livery.prefab != null ? livery.prefab.transform.Find(CabPoint) : null;
            return PrefabCabPoints[livery.id] = point != null ? point.localPosition : (Vector3?)null;
        }
    }
}
