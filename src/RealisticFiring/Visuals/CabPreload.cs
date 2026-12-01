using System.Collections.Generic;
using System.Linq;
using DV;
using HarmonyLib;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal static class CabPreload
    {
        private const float CheckEvery = 0.25f;

        // Cabs loaded or kept by this, beyond the engine the player is on.
        private static readonly HashSet<TrainCar> kept = new HashSet<TrainCar>();
        private static float nextCheck;

        // Rope solvers this paused, by the cab they belong to.
        private static readonly Dictionary<TrainCar, List<Behaviour>> paused = new Dictionary<TrainCar, List<Behaviour>>();

        // The detail step TrainPhysicsLod.SetLod is applying, while it runs.
        private static int? applying;

        /// <summary>Set when any cab loads, until the end of the mod's next update, so its cab fittings build at once.</summary>
        internal static bool FreshCab { get; private set; }

        /// <summary>How many cabs are kept loaded now, beside the engine the player is on.</summary>
        internal static int Count => kept.Count;

        /// <summary>How many kept cabs have their rope solvers paused now.</summary>
        internal static int Paused => paused.Count;

        internal static int Cap => Mathf.Clamp(Main.Settings.NearbyCabs, 0, Settings.MaxNearbyCabs);

        internal static void EndOfUpdate() => FreshCab = false;

        private static bool Fitted(TrainCar car) =>
            car != null && car.carLivery != null && car.carLivery.interiorPrefab != null
            && (FireboxRegistry.TryGet(car, out _) || RealisticOilFirebox.TryGet(car, out _));

        private static IEnumerable<TrainCar> Engines() =>
            FireboxRegistry.All.Select(f => f.Car)
                .Concat(RealisticOilFirebox.All.Select(f => f.Car))
                .Where(c => c != null)
                .Distinct();

        /// <summary>
        /// Loads the nearest fitted engines' cabs, one per check, and lets go
        /// of those beyond the cap.
        /// </summary>
        internal static void Update()
        {
            if (Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + CheckEvery;

            kept.RemoveWhere(c => c == null || !c.IsInteriorLoaded || c.physicsLod == null || c.physicsLod.PlayerInCar);
            foreach (var car in paused.Keys.ToList())
                if (car == null || !kept.Contains(car))
                    Wake(car);
            var player = PlayerManager.PlayerTransform;
            var cap = Cap;
            var wanted = cap <= 0 || player == null
                ? new List<TrainCar>()
                : Engines()
                    .Where(c => Fitted(c) && c.physicsLod != null && c.physicsLod.CurrentLod == 0 && !c.physicsLod.PlayerInCar)
                    .OrderBy(c => (c.transform.position - player.position).sqrMagnitude)
                    .Take(cap)
                    .ToList();

            foreach (var car in kept.Where(c => !wanted.Contains(c)).ToList())
            {
                kept.Remove(car);
                // Back to what the game shows at this distance: its stand-in.
                if (!car.physicsLod.PlayerInCar && car.physicsLod.CurrentLod >= 0)
                    car.UnloadInterior();
            }
            var next = wanted.FirstOrDefault(c => !c.IsInteriorLoaded);
            if (next != null)
            {
                next.LoadInterior();
                if (next.IsInteriorLoaded)
                    kept.Add(next);
            }
            foreach (var car in wanted.Where(c => c.IsInteriorLoaded))
                kept.Add(car);
            foreach (var car in kept)
                Pause(car);
        }

        private static bool IsRopeSolver(Behaviour b) => b != null && b.GetType().Name.StartsWith("ObiSolver");

        // Pauses a kept cab's rope solvers, once, while nobody is aboard.
        private static void Pause(TrainCar car)
        {
            if (paused.ContainsKey(car) || car.loadedInterior == null || car.physicsLod == null || car.physicsLod.PlayerInCar)
                return;
            var solvers = car.loadedInterior.GetComponentsInChildren<Behaviour>(true).Where(b => IsRopeSolver(b) && b.enabled).ToList();
            foreach (var solver in solvers)
                solver.enabled = false;
            paused[car] = solvers;
        }

        // Runs a cab's rope solvers again: as the player boards, or as the cab is let go.
        private static void Wake(TrainCar car)
        {
            if (!paused.TryGetValue(car, out var solvers))
                return;
            paused.Remove(car);
            foreach (var solver in solvers)
                if (solver != null)
                    solver.enabled = true;
        }

        /// <summary>
        /// Whether the game's own unloading should leave this cab: only as the
        /// player steps off, or comes within the closest detail step, and not
        /// with the setting at 0. Over the cap, the next check lets go of the
        /// farthest, so the engine just left is not unloaded and built again.
        /// </summary>
        private static bool Keeps(TrainCar car)
        {
            if (applying != 0 || Cap <= 0 || !Fitted(car) || car.physicsLod == null)
                return false;
            kept.Add(car);
            return true;
        }

        [HarmonyPatch(typeof(TrainPhysicsLod), "SetLod")]
        private static class SetLodPatch
        {
            private static void Prefix(int lod, out int? __state)
            {
                __state = applying;
                applying = lod;
            }

            private static void Postfix(TrainPhysicsLod __instance, int lod, int? __state)
            {
                applying = __state;
                if (lod == -1 || (__instance != null && __instance.PlayerInCar))
                {
                    var car = __instance != null ? __instance.GetComponent<TrainCar>() : null;
                    if (car != null)
                        Wake(car);
                }
            }
        }

        [HarmonyPatch(typeof(TrainCar), nameof(TrainCar.UnloadInterior))]
        private static class UnloadPatch
        {
            private static bool Prefix(TrainCar __instance)
            {
                if (Keeps(__instance))
                    return false;
                paused.Remove(__instance);
                return true;
            }
        }

        [HarmonyPatch(typeof(TrainCar), nameof(TrainCar.LoadInterior))]
        private static class LoadPatch
        {
            private static void Postfix(TrainCar __instance)
            {
                if (__instance != null && __instance.IsInteriorLoaded)
                    FreshCab = true;
            }
        }
    }
}
