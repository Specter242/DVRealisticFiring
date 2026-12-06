using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DV.CabControls;
using DV.Interaction;
using HarmonyLib;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Patches
{
 [HarmonyPatch(typeof(InsertItemIntoTargetHandler), "DoRaycastLogic")]
    internal static class FireDoorPickPatch
    {
        private static readonly int IgnoreRaycast = LayerMask.NameToLayer("Ignore Raycast");

        private sealed class DoorParts
        {
            public Collider[] Colliders;
        }

        // By the cab interior they were found in: an interior reloaded is a new object.
        private static readonly ConditionalWeakTable<GameObject, DoorParts> Found = new ConditionalWeakTable<GameObject, DoorParts>();
        private static readonly List<(Collider Collider, int Layer)> SetAside = new List<(Collider, int)>();

        private static void Prefix(InsertItemIntoTargetHandler __instance)
        {
            SetAside.Clear();
            if (IgnoreRaycast < 0 || !Main.Settings.AimShovelThroughDoor || VRManager.IsVREnabled())
                return;
            var grabber = __instance.GetComponent<Grabber>();
            var held = grabber != null ? grabber.CurrentItemHeld : null;
            if (held == null || held.GetComponent<ShovelNonPhysicalCoal>() == null)
                return;
            var car = PlayerManager.Car;
            if (car == null || car.loadedInterior == null || !FireboxRegistry.TryGet(car, out _))
                return;
            foreach (var collider in PartsOf(car).Colliders)
            {
                if (collider == null || collider.gameObject.layer == IgnoreRaycast)
                    continue;
                SetAside.Add((collider, collider.gameObject.layer));
                collider.gameObject.layer = IgnoreRaycast;
            }
        }

        private static void Finalizer()
        {
            foreach (var (collider, layer) in SetAside)
                if (collider != null)
                    collider.gameObject.layer = layer;
            SetAside.Clear();
        }

        private static DoorParts PartsOf(TrainCar car)
        {
            var interior = car.loadedInterior;
            if (Found.TryGetValue(interior, out var known))
                return known;
            var parts = new DoorParts { Colliders = Find(car) };
            Found.Add(interior, parts);
            Main.Mod?.Logger.Log($"Fire door parts set aside for the shovel's look on '{car.carLivery?.id}': {parts.Colliders.Length}");
            return parts;
        }

        private static Collider[] Find(TrainCar car)
        {
            var targets = new List<ItemUseTarget>();
            targets.AddRange(car.GetComponentsInChildren<ItemUseTarget>(true));
            targets.AddRange(car.loadedInterior.GetComponentsInChildren<ItemUseTarget>(true));
            var keep = new HashSet<Collider>();
            var fireboxTargets = new List<ItemUseTarget>();
            foreach (var target in targets)
            {
                if (target == null || !ShovelTargets.TryGetFirebox(target, out var owner, out _) || owner != car)
                    continue;
                fireboxTargets.Add(target);
                foreach (var collider in target.targetColliders)
                    if (collider != null)
                        keep.Add(collider);
            }
            var aside = new HashSet<Collider>();
            void Add(Collider collider)
            {
                if (collider != null && !keep.Contains(collider))
                    aside.Add(collider);
            }

            // The fire door: everything under its control's own object (the handle and the leaves, which a cab may
            // keep beside the control, as the FEF-3 does), unless that object is the whole cab or holds another control.
            var manager = car.loadedInterior.GetComponentInChildren<DV.HUD.InteriorControlsManager>(true);
            var door = manager != null && manager.TryGetControl(DV.HUD.InteriorControlsManager.ControlType.Firedoor, out var found) ? found.controlImplBase : null;
            if (door != null)
            {
                var root = door.transform.parent;
                if (root == null || root == car.loadedInterior.transform || root == car.transform || HoldsAnotherControl(root, door))
                    root = door.transform;
                foreach (var collider in root.GetComponentsInChildren<Collider>(true))
                    Add(collider);
            }
            // The firebox's targets' own other colliders (the S282's and S060's ignition collider in the box).
            foreach (var target in fireboxTargets)
                foreach (var collider in target.GetComponentsInChildren<Collider>(true))
                    if (collider.GetComponentInParent<ItemUseTarget>() == target)
                        Add(collider);
            var list = new Collider[aside.Count];
            aside.CopyTo(list);
            return list;
        }

        private static bool HoldsAnotherControl(Transform root, ControlImplBase door)
        {
            foreach (var control in root.GetComponentsInChildren<ControlImplBase>(true))
                if (control != door)
                    return true;
            return false;
        }
    }
}
