using System;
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
            // The door's own objects, each set aside whole: a layer belongs to the object, not the collider.
            public GameObject[] Objects;
        }

        // By the cab interior they were found in: an interior reloaded is a new object.
        private static readonly ConditionalWeakTable<GameObject, DoorParts> Found = new ConditionalWeakTable<GameObject, DoorParts>();

        // Each call keeps its own list in __state, so a pick run again inside another (by another mod's patch)
        // puts back only what it set aside itself; the outer call's objects are already aside and skipped.
        private static void Prefix(InsertItemIntoTargetHandler __instance, out List<(GameObject Object, int Layer)> __state)
        {
            __state = null;
            if (IgnoreRaycast < 0 || !Main.Settings.AimShovelThroughDoor || VRManager.IsVREnabled())
                return;
            var grabber = __instance.GetComponent<Grabber>();
            var held = grabber != null ? grabber.CurrentItemHeld : null;
            if (held == null || held.GetComponent<ShovelNonPhysicalCoal>() == null)
                return;
            var car = PlayerManager.Car;
            if (car == null || car.loadedInterior == null || !FireboxRegistry.TryGet(car, out _))
                return;
            foreach (var part in PartsOf(car).Objects)
            {
                if (part == null || part.layer == IgnoreRaycast)
                    continue;
                (__state ??= new List<(GameObject, int)>()).Add((part, part.layer));
                part.layer = IgnoreRaycast;
            }
        }

        private static void Finalizer(List<(GameObject Object, int Layer)> __state)
        {
            if (__state == null)
                return;
            foreach (var (part, layer) in __state)
                if (part != null)
                    part.layer = layer;
        }

        private static DoorParts PartsOf(TrainCar car)
        {
            var interior = car.loadedInterior;
            if (Found.TryGetValue(interior, out var known))
            {
                // A part destroyed in place (a cab rebuilding its door) may have been replaced: look again.
                if (Array.TrueForAll(known.Objects, part => part != null))
                    return known;
                Found.Remove(interior);
            }
            var parts = new DoorParts { Objects = Find(car, out var shared) };
            Found.Add(interior, parts);
            Main.Mod?.Logger.Log($"Fire door parts set aside for the shovel's look on '{car.carLivery?.id}': {parts.Objects.Length}"
                + (shared > 0 ? $" ({shared} kept: they hold the firebox target)" : ""));
            return parts;
        }

        private static GameObject[] Find(TrainCar car, out int shared)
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
            var aside = new HashSet<GameObject>();
            var heldBack = new HashSet<GameObject>();
            void Add(Collider collider)
            {
                if (collider == null || keep.Contains(collider))
                    return;
                // Never an object that also holds a target collider: moving it would hide the target too.
                var part = collider.gameObject;
                foreach (var other in part.GetComponents<Collider>())
                    if (keep.Contains(other))
                    {
                        heldBack.Add(part);
                        return;
                    }
                aside.Add(part);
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
            shared = heldBack.Count;
            var list = new GameObject[aside.Count];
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
