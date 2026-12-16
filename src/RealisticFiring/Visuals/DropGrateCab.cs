using System.Collections.Generic;
using System.Linq;
using DV;
using DV.Simulation.Cars;
using DV.Simulation.Ports;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The drop grate's lever in the cab: a floor lever like the stoker's
    /// operating lever (the S282's cylinder cock lever) with two notches,
    /// Closed and Open, standing beside the loco's fire-dump lever with a
    /// DROP GRATE plate on the floor; on the S282 and S060 a copy of the
    /// dump lever itself, in the deck plate's second socket. Opened, whatever lies on the drop
    /// grate's zones falls through (see <see cref="RealisticFirebox.DropGrateControl"/>).
    /// </summary>
    internal static class DropGrateCab
    {
        internal const string RootName = "[RealisticFiring drop grate]";
        private static readonly string[] Notches = { "Closed", "Open" };

        // Where the lever stands from the fire-dump lever, in the car frame (x
        // right, z forward), in m: a foot aft of it, unless seated in LocomotiveProfiles.
        private static readonly Vector3 DefaultFromDump = new Vector3(0f, 0f, -0.3f);

        // Seats set this session on the seating bench (SeatingBench, a
        // development tool), by livery: they come first and are never saved.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, Vector3> DevPlacements = new Dictionary<string, Vector3>();
#endif

        /// <summary>Where the lever stands from the fire-dump lever for <paramref name="livery"/>: the bench's seat, the profile's, or the default.</summary>
        internal static Vector3 SeatFor(string livery) =>
#if PUBLIC_RELEASE
            LocomotiveProfiles.For(livery)?.Cab.DropGrateOffset is Vector3 seated ? seated
            : MakerFitRegistry.TryGetDropGrate(livery, out var maker) ? maker
#else
            DevPlacements.TryGetValue(livery, out var dev) ? dev
            : LocomotiveProfiles.For(livery)?.Cab.DropGrateOffset is Vector3 seated ? seated
            : MakerFitRegistry.TryGetDropGrate(livery, out var maker) ? maker
#endif
            : FiringFrame.Reversed(livery) ? -DefaultFromDump // aft of the door is forward on an engine fired from the front
            : DefaultFromDump;

        /// <summary>
        /// Where the lever stands on <paramref name="car"/>: in a cab laid out for two (<see cref="S282TwoPersonCab"/>),
        /// its profile's seat for that layout; otherwise as <see cref="SeatFor(string)"/>. The bench's seat comes first.
        /// </summary>
        internal static Vector3 SeatFor(TrainCar car)
        {
#if !PUBLIC_RELEASE
            if (DevPlacements.ContainsKey(car.carLivery.id))
                return SeatFor(car.carLivery.id);
#endif
            return S282TwoPersonCab.Applies(car) && LocomotiveProfiles.For(car.carLivery.id)?.Cab.DropGrateOffsetTwoPerson is Vector3 two
                ? two
                : SeatFor(car.carLivery.id);
        }

        private static readonly Dictionary<string, Vector3> SocketFromDump = new Dictionary<string, Vector3>
        {
            ["LocoS282A"] = new Vector3(0.069f, 0f, 0f),
            ["LocoS060"] = new Vector3(-0.0737f, -0.0088f, 0f),
        };
        private const string DumpHolderPath = "Center/CoalDump";
        private const string DumpControlName = "C_CoalDump";
        private const float SocketLeverScale = 1.01f;

        private static readonly Dictionary<TrainCar, Transform> Interiors = new Dictionary<TrainCar, Transform>();

        /// <summary>Rebuilds the lever in every loaded cab, as the seating bench moves it.</summary>
        public static void RebuildLoaded()
        {
            foreach (var pair in Interiors.ToList())
            {
                var car = pair.Key;
                var interior = pair.Value;
                if (car == null || interior == null || car.loadedInterior == null || car.loadedInterior.transform != interior)
                {
                    Interiors.Remove(car);
                    continue;
                }
                var old = interior.Find(RootName);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);
                var result = Attach(car, interior);
                if (result != null)
                    Main.Mod.Logger.Log($"{car.LogName()}: {result}");
            }
        }

        /// <summary>Rebuilds the lever in <paramref name="car"/>'s cab where it is already built, as the cab's layout changes.</summary>
        public static void Rebuild(TrainCar car, Transform interior)
        {
            var old = interior != null ? interior.Find(RootName) : null;
            if (old == null)
                return;
            Object.DestroyImmediate(old.gameObject);
            var result = Attach(car, interior);
            if (result != null)
                Main.Mod.Logger.Log($"{car.LogName()}: {result}");
        }

        // The floor is looked for straight down from this far above the dump
        // lever's pivot, which on the S282 sits just under the deck.
        private const float SearchAbove = 0.6f;
        private const float FallbackRise = 0.07f;

        /// <summary>Builds the lever in a loaded cab. Returns a sentence for the log, or null when not wanted.</summary>
        public static string Attach(TrainCar car, Transform interior)
        {
            // The interior where the car is, before anything is read from it (CabRay).
            CabRay.Settle(car);
            // An oil burner has no grate to drop (S282OilCab).
            if (car == null || interior == null || interior.Find(RootName) != null || OilBurnerFit.IsOilBurner(car) || !FireboxRegistry.TryGet(car, out var firebox))
                return null;
            var controller = car.SimController;
            var flow = controller != null ? controller.SimulationFlow : null;
            if (flow == null || !flow.TryGetPort(RealisticFirebox.DropGrateControl.PortId, out var port))
                return null;

            // The fire-dump lever: whatever feeds the firebox's dump control.
            var graph = controller.connectionsDefinition;
            var dumpPort = graph != null && graph.portReferenceConnections != null
                ? graph.portReferenceConnections.FirstOrDefault(r => r.portReferenceId == $"{firebox.id}.COAL_DUMP_CONTROL")?.portId
                : null;
            var dump = dumpPort == null ? null : interior.GetComponentsInChildren<InteractablePortFeeder>(false)
                .FirstOrDefault(f => f.portId == dumpPort)?.transform;
            if (dump == null)
                return $"no fire-dump lever ('{dumpPort}') in the cab to put the drop grate lever by";

            // The fire-dump lever also rocks the grate; a quick flick threw it
            // full travel, so a short rock was hard to give. Make its drag finer.
            var feel = dump.GetComponent<Patches.LeverFeel>() ?? dump.gameObject.AddComponent<Patches.LeverFeel>();
            feel.Sensitivity = () => Main.Settings.GrateLeverSensitivity;

            if (!Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var livery) || livery.interiorPrefab == null)
                return $"no {StokerCab.SourceLivery} cab to take the drop grate lever from";
            var cabPrefab = livery.interiorPrefab.transform;
            var sourceValve = cabPrefab.Find(StokerCab.SourceValve);
            var sourceControl = sourceValve != null ? sourceValve.Find(StokerCab.SourceControl) : null;
            var sourceLabel = cabPrefab.Find(StokerCab.SourceLabel);

            Interiors[car] = interior;
            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(interior, false);

            System.Func<string> hover = () => $"{RealisticFirebox.DropGrateControl.Label}: {(port.Value > 0.5f ? "open" : "closed")}";
            if (SocketFromDump.TryGetValue(car.carLivery.id, out var socket) && dump.name == DumpControlName && car.carLivery.interiorPrefab != null)
            {
                var socketed = BuildInSocket(car.carLivery.interiorPrefab.transform, socket, root.transform, interior, dump, port, hover);
                if (socketed != null)
                {
                    root.SetActive(true);
                    var foot = car.transform.InverseTransformPoint(socketed.position);
                    return $"drop grate lever, a copy of the fire-dump lever, in the deck plate's second socket at ({foot.x:F2}, {foot.y:F2}, {foot.z:F2}) m; " +
                           $"the drop grate covers {string.Join(", ", firebox.Model.DropGrate)}";
                }
            }

            var offset = SeatFor(car);
            if (CompactCabFittings.Fits(car.carLivery.id)
                && CompactCabFittings.DropGrate(car, root.transform, cabPrefab, dump, offset, port, Notches, hover))
            {
                root.SetActive(true);
                return $"drop grate in its deck bearing, {offset.x:F3} m across and {offset.z:F3} m along from '{dump.name}'";
            }
            var spot = dump.position + car.transform.TransformVector(offset);
            var onFloor = true;
            Vector3 floor;
            var stand = BoringCabFittings.TryGet(car.carLivery.id, "grate", out var boringPedestal);
            if (stand && LocomotiveProfiles.For(car.carLivery.id).Cab.BoringDeckHeight is float deck)
            {
                var at = car.transform.InverseTransformPoint(spot);
                floor = car.transform.TransformPoint(new Vector3(at.x, deck, at.z));
            }
            else if (!StokerCab.TryFindFloor(car, spot + car.transform.up * SearchAbove, out floor))
            {
                onFloor = false;
                floor = spot + car.transform.up * FallbackRise;
            }

            var pedestal = car.carLivery.id == SantaFeBr95Fittings.Br95
#if !PUBLIC_RELEASE
                && !DevPlacements.ContainsKey(car.carLivery.id)
#endif
                ? SantaFeBr95Fittings.Get("grate95") : null;
            if (pedestal != null)
            {
                floor = SantaFeBr95Fittings.Mount(car, root.transform, "grate95", pedestal, cabPrefab).position;
                onFloor = true;
            }
            var holder = StokerCab.BuildFloorLever(cabPrefab, root.transform, car, floor, RealisticFirebox.DropGrateControl.Id,
                RealisticFirebox.DropGrateControl.PortId, port, Notches, hover);
            if (holder == null)
            {
                Object.Destroy(root);
                return $"no cylinder cock lever in the {StokerCab.SourceLivery} cab to copy for the drop grate";
            }
            if (pedestal != null)
            {
                // The donor's cylinder-cock linkage projects below the wooden deck.
                // The pedestal supplies its own pin through the moving handle.
                foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.StartsWith("s282_lever_cylinder_cock_part"))
                        r.enabled = false;
            }
            if (stand)
            {
                // The crank hangs 109 mm below the pivot. Seat the entire copy
                // (including its static interaction box) in the raised bearings.
                var control = holder.Find(StokerCab.SourceLeverControl);
                var facing = FiringFrame.Of(car).rotation;
                holder.rotation = facing * Quaternion.Inverse(control.localRotation);
                holder.position += floor + car.transform.up * BoringCabFittings.PivotHeight - control.position;
                BoringCabFittings.Mount(boringPedestal, root.transform, floor, facing);
            }
            else if (sourceControl != null)
                StokerCab.PlaceFloorLabel(holder, root.transform, sourceControl, sourceLabel, car, floor, "DROP GRATE");
            root.SetActive(true);

            var local = car.transform.InverseTransformPoint(floor);
            return $"drop grate lever on the floor at ({local.x:F2}, {local.y:F2}, {local.z:F2}) m, " +
                   $"({offset.x:F2}, {offset.z:F2}) m from the fire-dump lever '{dump.name}'" + (onFloor ? "" : " (no floor found; guessed)") +
                   $"; the drop grate covers {string.Join(", ", firebox.Model.DropGrate)}";
        }

        // A copy of the car's own cab prefab's fire-dump lever, unwoken, posed as the loaded one is and moved into the second
        // socket, working the drop grate. Returns its control, or null when there is none to copy.
        private static Transform BuildInSocket(Transform cabPrefab, Vector3 socket, Transform root, Transform interior, Transform dump,
            LocoSim.Implementations.Port port, System.Func<string> hover)
        {
            var source = cabPrefab.Find(DumpHolderPath);
            var loaded = dump.parent;
            if (source == null || source.Find(DumpControlName) == null || loaded == null)
                return null;
            var holder = Object.Instantiate(source.gameObject, root, false).transform;
            CopiedMaterials.Own(holder.gameObject);
            holder.name = RealisticFirebox.DropGrateControl.Id;
            holder.SetPositionAndRotation(loaded.position + interior.TransformVector(socket), loaded.rotation);
            var control = holder.Find(DumpControlName);
            foreach (Transform part in control)
                if (part.GetComponentInChildren<Renderer>(true) != null)
                    part.localScale *= SocketLeverScale;
            if (!StokerCab.RewireNotchedLever(control, RealisticFirebox.DropGrateControl.PortId, port, Notches, hover))
            {
                Object.Destroy(holder.gameObject);
                return null;
            }
            return control;
        }
    }
}
