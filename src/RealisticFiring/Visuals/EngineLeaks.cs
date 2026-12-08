using System.Collections.Generic;
using System.Linq;
using DV.Simulation.Ports;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal static class EngineLeaks
    {
        private const string Livery = "LocoS282A";

        // Where the pump stands when its sound can't be found, m in the car's
        // frame: where the game plays the S282's pump (its interior's
        // AirPump_Layered, job 4223), beside the smokebox on the right.
        private static readonly Vector3 PumpFallback = new Vector3(0.58f, 1.59f, 10.17f);

        // The sound sits inside the smokebox's width; the pump hangs outside it.
        private const float PumpOut = 1.05f;

        // From the pump's middle: the steam cylinder's rod packing (the
        // pump's top), and its drain (its foot).
        private static readonly Vector3 PackingFromPump = new Vector3(0f, 0.35f, 0f);
        private static readonly Vector3 DrainFromPump = new Vector3(0f, -0.45f, 0f);

        // The turret: on the firebox's top just ahead of the cab, a little
        // under the safety valves' height (the S282's stand on its dome, mid-boiler).
        private const float TurretAheadOfCab = 1.6f;
        private const float TurretDown = 0.3f;

        private const float CheckEvery = 1f;
        private static float nextCheck;
        private static readonly Dictionary<TrainCar, object> Added = new Dictionary<TrainCar, object>();
        private static readonly List<RealisticFirebox> Scratch = new List<RealisticFirebox>();

        public static void Update()
        {
            if (Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + CheckEvery;
            foreach (var gone in Added.Keys.Where(c => c == null).ToList())
                Added.Remove(gone);
            Scratch.Clear();
            FireboxRegistry.CopyTo(Scratch);
            foreach (var firebox in Scratch)
            {
                var car = firebox?.Car;
                if (car == null || car.carLivery == null || car.carLivery.id != Livery)
                    continue;
                if (!EngineVents.TryGet(car, out var steam, out var add))
                    continue;
                if (Added.TryGetValue(car, out var had) && ReferenceEquals(had, steam))
                    continue;
                Added[car] = steam;
                Add(car, add);
            }
        }

        private static void Add(TrainCar car, EngineVents.Adder add)
        {
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            if (flow == null)
                return;
            var pump = flow.OrderedSimComps.OfType<SteamCompressor>().FirstOrDefault();
            var ports = new[] { "injector.EXT_IN", "blower.EXT_IN", "dynamoControl.EXT_IN", "compressorControl.EXT_IN" }
                .Select(id => flow.TryGetPort(id, out var port) ? port : null).Where(p => p != null).ToArray();
            var boiler = pump != null ? pump.steamPressure : null;
            float Gauge() => boiler != null ? VentSteam.Gauge(boiler.Value) : 0f;
            var notes = new List<string>();

            if (pump != null)
            {
                var model = new AirPumpLeaks();
                var frame = -1;
                AirPumpLeaks Now()
                {
                    if (frame != Time.frameCount)
                    {
                        frame = Time.frameCount;
                        model.Update(Time.deltaTime, Gauge(), pump.compressorControl.Value > 0.01f, pump.productionRateNormalizedReadOut.Value);
                    }
                    return model;
                }
                var at = PumpPlace(car, out var found);
                var outward = new Vector3(at.x < 0f ? -1f : 1f, 0f, 0f);
                add("air pump packing", VentKind.Weep, at + PackingFromPump, outward + Vector3.up, () => Now().Weep);
                add("air pump stroke", VentKind.Gland, at + PackingFromPump, outward + 0.6f * Vector3.up, () => Now().Puff);
                add("air pump drain", VentKind.Gland, at + DrainFromPump, outward - Vector3.up, () => Now().ColdBlow);
                notes.Add($"air pump {found} at ({at.x:F2}, {at.y:F2}, {at.z:F2})");
            }

            var turret = TurretPlace(car, out var turretFound);
            if (turret.HasValue)
            {
                add("turret valve stems", VentKind.Weep, turret.Value, new Vector3(0.3f, 1f, 0f),
                    () => TurretLeaks.Weep(Gauge(), AnyOpen(ports)));
                notes.Add($"turret {turretFound} at ({turret.Value.x:F2}, {turret.Value.y:F2}, {turret.Value.z:F2})");
            }
            else
                notes.Add("no turret: no safety valve found");
            Main.Mod.Logger.Log($"{car.ID}: leaks around the engine (#190): {string.Join("; ", notes)}");
        }

        private static bool AnyOpen(LocoSim.Implementations.Port[] ports)
        {
            for (var i = 0; i < ports.Length; i++)
            {
                if (ports[i].Value > 0.05f)
                    return true;
            }
            return false;
        }

        // The pump where the game plays its sound: the layered audio its
        // compressor's port drives. Else a place on the left running board.
        private static Vector3 PumpPlace(TrainCar car, out string how)
        {
            var readers = car.GetComponentsInChildren<LayeredAudioPortReader>(true).AsEnumerable();
            if (car.loadedInterior != null)
                readers = readers.Concat(car.loadedInterior.GetComponentsInChildren<LayeredAudioPortReader>(true));
            var reader = readers
                .FirstOrDefault(r => r != null && r.portId != null && r.portId.IndexOf("compressor", System.StringComparison.OrdinalIgnoreCase) >= 0
                                     && r.portId.IndexOf("Control", System.StringComparison.OrdinalIgnoreCase) < 0);
            if (reader != null)
            {
                how = $"at its sound ({reader.portId}, {reader.gameObject.name})";
                return Outside(car.transform.InverseTransformPoint(reader.transform.position));
            }
            how = "where the game plays it on the S282 (its interior not loaded)";
            return Outside(PumpFallback);
        }

        private static Vector3 Outside(Vector3 at) =>
            Mathf.Abs(at.x) >= PumpOut ? at : new Vector3(at.x < 0f ? -PumpOut : PumpOut, at.y, at.z);

        private static Vector3? TurretPlace(TrainCar car, out string how)
        {
            var cab = CabZ(car);
            var valve = car.GetComponentsInChildren<Transform>(true)
                .Where(t => t != null && t.name.IndexOf("Safety", System.StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(t => car.transform.InverseTransformPoint(t.position))
                .Where(p => p.y > 2f)
                .OrderBy(p => Mathf.Abs(p.z - cab))
                .Cast<Vector3?>()
                .FirstOrDefault();
            if (!valve.HasValue)
            {
                how = "";
                return null;
            }
            how = "ahead of the cab, under the safety valve's height";
            var ahead = Mathf.Sign(valve.Value.z - cab);
            return new Vector3(0f, valve.Value.y - TurretDown, cab + ahead * TurretAheadOfCab);
        }

        // Where the game stands a player in the cab, along the car, as the booster's steam finds it.
        private static float CabZ(TrainCar car)
        {
            var point = car.transform.Find(TrainCarColliders.CAB_NAME);
            if (point == null && car.interior != null)
                point = car.interior.Find(TrainCarColliders.CAB_NAME);
            return point != null ? car.transform.InverseTransformPoint(point.position).z : 0f;
        }
    }
}
