using System.Collections.Generic;
using System.Linq;
using DV;
using DV.CabControls;
using DV.Simulation.Controllers;
using HarmonyLib;
using Obi;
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

        // Rope solvers and keyboard controls this paused, by the cab they belong to.
        private static readonly Dictionary<TrainCar, List<Behaviour>> paused = new Dictionary<TrainCar, List<Behaviour>>();

        // The same solvers and keyboard controls, for the patches to look up.
        private static readonly HashSet<Behaviour> idle = new HashSet<Behaviour>();

        // Whistle cords just woken, and when they may blow the whistle again: the game's own wait for a new cab's.
        private static readonly Dictionary<WhistleRopeController, float> settling = new Dictionary<WhistleRopeController, float>();
        private const float SettleSeconds = 1.5f;

        // The detail step TrainPhysicsLod.SetLod is applying, while it runs.
        private static int? applying;

        /// <summary>Set when any cab loads, until the end of the mod's next update, so its cab fittings build at once.</summary>
        internal static bool FreshCab { get; private set; }

        /// <summary>How many cabs are kept loaded now, beside the engine the player is on.</summary>
        internal static int Count => kept.Count;

        /// <summary>How many kept cabs have their rope solvers and keys paused now.</summary>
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
                    .Where(c => Fitted(c) && c.physicsLod != null && !c.physicsLod.PlayerInCar
                        && (c.physicsLod.CurrentLod == 0 || (c.physicsLod.CurrentLod == 1 && kept.Contains(c))))
                    .OrderBy(c => c.physicsLod.CurrentLod)
                    .ThenBy(c => (c.transform.position - player.position).sqrMagnitude)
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

        // Pauses a kept cab's rope solvers, and stops its keys, once, while nobody is aboard.
        private static void Pause(TrainCar car)
        {
            if (paused.ContainsKey(car) || car.loadedInterior == null || car.physicsLod == null || car.physicsLod.PlayerInCar)
                return;
            var solvers = car.loadedInterior.GetComponentsInChildren<Behaviour>(true).Where(b => IsRopeSolver(b) && b.enabled).ToList();
            foreach (var solver in solvers)
                solver.enabled = false;
            var held = solvers.Concat(car.loadedInterior.GetComponentsInChildren<InteractablesKeyboardControl>(true)).ToList();
            paused[car] = held;
            idle.UnionWith(held);
        }

        // Runs a cab's rope solvers and keys again: as the player boards, or as the cab is let go.
        private static void Wake(TrainCar car)
        {
            if (!Forget(car, out var held))
                return;
            foreach (var b in held)
                if (b != null && IsRopeSolver(b))
                    b.enabled = true;
            settling.Keys.Where(w => w == null).ToList().ForEach(w => settling.Remove(w));
            if (car != null && car.loadedInterior != null)
                foreach (var whistle in car.loadedInterior.GetComponentsInChildren<WhistleRopeController>(true))
                    settling[whistle] = Time.time + SettleSeconds;
        }

        private static bool Forget(TrainCar car, out List<Behaviour> held)
        {
            if (!paused.TryGetValue(car, out held))
                return false;
            paused.Remove(car);
            idle.ExceptWith(held);
            idle.RemoveWhere(b => b == null);
            return true;
        }

        /// <summary>
        /// Whether the game's own unloading should leave this cab: only as the
        /// player steps off or moves between the two nearest steps, and not
        /// with the setting at 0. Over the cap, the next check lets go of the
        /// farthest, so the engine just left is not unloaded and built again.
        /// </summary>
        private static bool Keeps(TrainCar car)
        {
            if ((applying != 0 && applying != 1) || Cap <= 0 || !Fitted(car) || car.physicsLod == null)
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

            // A finalizer, so a detail step that throws (another mod's handler) is not taken as still under way:
            // every nearby cab would then stay loaded for the session.
            private static void Finalizer(int? __state) => applying = __state;

            private static void Postfix(TrainPhysicsLod __instance, int lod)
            {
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
                Forget(__instance, out _);
                return true;
            }
        }

        // A kept cab's keyboard control skips its tick until the player boards.
        [HarmonyPatch(typeof(InteractablesKeyboardControl), "Update")]
        private static class KeysPatch
        {
            private static bool Prefix(InteractablesKeyboardControl __instance) => !idle.Contains(__instance);
        }

        [HarmonyPatch(typeof(InteractablesKeyboardControl), "FixedUpdate")]
        private static class FixedKeysPatch
        {
            private static bool Prefix(InteractablesKeyboardControl __instance) => !idle.Contains(__instance);
        }

        // A woken cord's whistle waits while the cord settles.
        [HarmonyPatch(typeof(WhistleRopeController), "Update")]
        private static class WhistleSettlePatch
        {
            private static bool Prefix(WhistleRopeController __instance)
            {
                if (settling.Count == 0 || !settling.TryGetValue(__instance, out var until))
                    return true;
                if (Time.time < until)
                    return false;
                settling.Remove(__instance);
                return true;
            }
        }

        // A paused rope solver takes no forces: it would only gather them for the moment it runs again.
        [HarmonyPatch(typeof(CabItemObiRope), nameof(CabItemObiRope.ApplyForce))]
        private static class RopeForcePatch
        {
            private static bool Prefix(ObiSolver ___solver) => ___solver == null || !idle.Contains(___solver);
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
