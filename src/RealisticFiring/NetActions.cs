using System;
using System.Collections.Generic;
using System.Linq;
using LocoSim.Implementations;
using LocoSim.Resources;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring
{
 internal static class NetActions
    {
        // A player this close to a loco, in m, may work its fire.
        internal const float Reach = 30f;

        // Flue sand in one throw, and coal in one shovelful, at most, in kg.
        private const float MostSand = 20f;
        private const float MostCoal = 60f;

        // Shovelful carries the sender's keypad choice in Direction. A point
        // throw (including older senders) leaves it at the default of -1.
        internal const int HalfRow = 1;

        // The boiler each other player works the hand pump of here.
        private static readonly Dictionary<byte, InjectorRig> PumpingBy = new Dictionary<byte, InjectorRig>();

        /// <summary>
        /// Carries out <paramref name="action"/> from <paramref name="player"/>
        /// on <paramref name="car"/>; <paramref name="tell"/> takes what that
        /// player is told back. The values are as sent, checked here.
        /// </summary>
        internal static void Apply(TrainCar car, byte player, FireAction action, int zoneSent, int direction, float value, Action<string> tell)
        {
            if (car == null)
                return;
            var zone = zoneSent >= 0 && zoneSent < GrateLayout.ZoneCount ? (GrateZone?)zoneSent : null;
            FireboxRegistry.TryGet(car, out var firebox);
            InjectorRig.TryGet(car, out var rig);
            switch (action)
            {
                case FireAction.Shake:
                    firebox?.ShakeGrate();
                    break;
                case FireAction.Wiggle:
                    firebox?.ShakeGrate(ShakeStroke.Wiggle);
                    break;
                case FireAction.Rake when zone.HasValue:
                    firebox?.Rake(zone.Value);
                    break;
                case FireAction.Slice when zone.HasValue:
                    firebox?.Slice(zone.Value);
                    break;
                case FireAction.Push when zone.HasValue && Enum.IsDefined(typeof(GrateDirection), direction):
                    firebox?.Push(zone.Value, (GrateDirection)direction);
                    break;
                case FireAction.HandPumpOn:
                case FireAction.HandPumpOff:
                    // A player pumps one boiler at a time: any other they were
                    // pumping is let go, and only their own hand comes off.
                    if (PumpingBy.TryGetValue(player, out var pumped) && (pumped != rig || action == FireAction.HandPumpOff))
                    {
                        pumped.RemotePump(player, false);
                        PumpingBy.Remove(player);
                    }
                    if (action == FireAction.HandPumpOn && rig != null)
                    {
                        rig.RemotePump(player, true);
                        PumpingBy[player] = rig;
                        // Why it does nothing, if it does, as this game's own press is told.
                        tell(HandPump.Notice(rig.HandPumpStop, InjectorRig.HandPumpMaxPressure - 1f, rig.OwnTanks, Readout));
                    }
                    break;
                case FireAction.Hydrant:
                    // An old client's key: the stand's water hose does it now.
                    tell(FireController.HydrantHint);
                    break;
                case FireAction.SteamLine:
                    if (RealisticOilFirebox.TryGet(car, out var lined))
                        tell(FireController.ToggleSteamLine(lined));
                    break;
                case FireAction.SetValveStop:
                    if (RealisticOilFirebox.TryGet(car, out var burner))
                        tell(burner.SetValveStop(value, remote: true));
                    break;
                case FireAction.Shovelful:
                    firebox?.DeliverShovelful(Mathf.Clamp(value, 0f, MostCoal), zone,
                        guestHalfRow: direction == HalfRow && LocomotiveProfiles.For(car)?.NarrowFirebox == true);
                    break;
                // A guest's own piece of wood or rag, its Multiplayer sharing no items (0.1.16).
                case FireAction.Wood when zone.HasValue:
                    FuelFireboxIntake.Take(car, StartingFuelKind.Wood, 0f, false, zone.Value);
                    break;
                case FireAction.Rag when zone.HasValue:
                    FuelFireboxIntake.Take(car, StartingFuelKind.Rag, Mathf.Clamp(value, 0f, RagFuel.OilCapacity), direction == 1, zone.Value);
                    break;
                case FireAction.StoveWood:
                    if (CabooseStoveRig.TryGet(car, out var stoveWood))
                        stoveWood.TakeFuel(StartingFuelKind.Wood, 0f, false);
                    break;
                case FireAction.StoveRag:
                    if (CabooseStoveRig.TryGet(car, out var stoveRag))
                        stoveRag.TakeFuel(StartingFuelKind.Rag, Mathf.Clamp(value, 0f, RagFuel.OilCapacity), direction == 1);
                    break;
                case FireAction.StoveIgnite:
                    if (CabooseStoveRig.TryGet(car, out var stoveIgnite))
                        stoveIgnite.TryIgniteFromHost();
                    break;
                case FireAction.StoveDoorToggle:
                    if (CabooseStoveRig.TryGet(car, out var stoveDoor) && stoveDoor.ToggleFallbackDoorFromHost())
                        tell(stoveDoor.FallbackDoorOpen ? "Caboose stove door opened" : "Caboose stove door shut");
                    break;
                case FireAction.FiremanMode when FiremanRig.TryGet(car, out var fireman)
                                                 && Enum.IsDefined(typeof(FiremanMode), (int)value):
                    fireman.SetMode((FiremanMode)(int)value);
                    tell($"Fireman: {(FiremanMode)(int)value}");
                    break;
                case FireAction.FiremanCall when FiremanRig.TryGet(car, out var called)
                                                 && Enum.IsDefined(typeof(FiremanCall), (int)value):
                    called.Fireman.Call = (FiremanCall)(int)value;
                    break;
                case FireAction.Sand:
                    if (RealisticOilFirebox.TryGet(car, out var oil))
                    {
                        var thrown = TakeSand(car, Mathf.Clamp(value, 0f, MostSand));
                        if (thrown > 0f)
                            oil.ThrowSand(thrown);
                    }
                    break;
                case FireAction.Ignite:
                    firebox?.IgniteFromRequest();
                    break;
            }
        }

        /// <summary>On the loco, on a car coupled to it (its tender), or within <see cref="Reach"/>.</summary>
        internal static bool Near(Vector3 position, TrainCar on, TrainCar car)
        {
            if (car == null)
                return false;
            if (on == car)
                return true;
            if (on != null && new[] { car.frontCoupler, car.rearCoupler }.Any(c => c != null && c.coupledTo != null && c.coupledTo.train == on))
                return true;
            return (position - car.transform.position).sqrMagnitude <= Reach * Reach;
        }

        /// <summary>A player who left, or whose action can no longer reach the loco, lets go of the hand pump.</summary>
        internal static void LetGo(byte player)
        {
            if (!PumpingBy.TryGetValue(player, out var rig))
                return;
            rig?.RemotePump(player, false);
            PumpingBy.Remove(player);
        }

        /// <summary>Every other player lets go of <paramref name="car"/>'s hand pump: this game no longer simulates it.</summary>
        internal static void LetGoOf(TrainCar car)
        {
            foreach (var player in PumpingBy.Where(p => p.Value == null || p.Value.Car == car).Select(p => p.Key).ToList())
                LetGo(player);
        }

        /// <summary>Forgets who pumped, as a new session starts.</summary>
        internal static void Forget() => PumpingBy.Clear();

        /// <summary>Every other player lets go: the session ended.</summary>
        internal static void LetGoAll()
        {
            foreach (var pumping in PumpingBy)
                pumping.Value?.RemotePump(pumping.Key, false);
            PumpingBy.Clear();
        }

        // The loco's own sand, taken here for another player's throw.
        private static float TakeSand(TrainCar car, float kg)
        {
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            var sand = flow?.OrderedSimComps.OfType<ResourceContainer>().FirstOrDefault(c => c.resourceType == ResourceContainerType.SAND);
            if (sand == null)
                return 0f;
            var taken = Mathf.Min(kg, Mathf.Max(0f, sand.amountReadOut.Value));
            if (taken > 0f)
                sand.consumeExtIn.Value = taken;
            return taken;
        }
    }
}
