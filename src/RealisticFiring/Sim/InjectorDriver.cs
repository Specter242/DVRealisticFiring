using System.Runtime.CompilerServices;
using LocoSim.Definitions;
using LocoSim.Implementations;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// Another mod's hand on an engine's realistic injector where no fireman
    /// of this mod is there to work it: with Realistic Coal Fireboxes off, an
    /// engine still gets realistic injectors, but no fireman, and AI Engineer,
    /// moving only the cab's lever, opened the water valve with the steam shut
    /// and never fed (ZAWADl, 12 Dec 2026; tracker #333). Worked a step a tick
    /// with <see cref="InjectorDrive"/>, as the fireman works his backup, at
    /// a hand's pace; a control the player moves is theirs for a while, as
    /// the fireman's are.
    /// </summary>
    internal static class InjectorDriver
    {
        private const float LeverPace = 1.2f;
        private const float ValvePace = 3f;

        private sealed class Hands
        {
            public InjectorCircuit Circuit;
            public FiremanHand Feed;
            public FiremanHand Steam;
        }

        private static readonly ConditionalWeakTable<TrainCar, Hands> ByCar = new ConditionalWeakTable<TrainCar, Hands>();

        /// <summary>Whether <paramref name="loco"/> has a realistic injector here that no fireman of this mod works.</summary>
        public static bool Available(TrainCar loco) =>
            loco != null && !Net.IsGuest && !FiremanRig.TryGet(loco, out _)
            && InjectorRig.TryGet(loco, out var rig) && rig.Circuits.Count > 0 && Control(rig.Circuits[0].Feed) != null;

        private static Port Control(Port port) => port != null && port.type == PortType.EXTERNAL_IN ? port : null;

        /// <summary>
        /// Works the first injector a step toward <paramref name="feed"/>
        /// (0 stops it; above 0, the water valve wanted once it sings).
        /// False where <see cref="Available"/> isn't so: the caller works its
        /// own lever then.
        /// </summary>
        public static bool Work(TrainCar loco, float feed)
        {
            if (!Available(loco) || !InjectorRig.TryGet(loco, out var rig))
                return false;
            var circuit = rig.Circuits[0];
            if (!ByCar.TryGetValue(loco, out var hands) || hands.Circuit != circuit)
            {
                ByCar.Remove(loco);
                hands = new Hands
                {
                    Circuit = circuit,
                    Feed = new FiremanHand("injector", Control(circuit.Feed), LeverPace),
                    // A fixed lifter's one notched lever is its steam valve and its feed (the JK3's).
                    Steam = !circuit.FixedWater && Control(circuit.SteamValve) != null
                        ? new FiremanHand("injector steam", Control(circuit.SteamValve), ValvePace)
                        : null,
                };
                ByCar.Add(loco, hands);
            }
            var jet = circuit.Injector;
            var steamValve = circuit.FixedWater ? null : circuit.SteamValve;
            var (water, steam) = InjectorDrive.Step(feed > 0f, feed, jet.State, circuit.Feed.Value, steamValve != null,
                steamValve != null ? steamValve.Value : 0f, 0f, rig.BoilerPressure, jet.Spec.StartPressure,
                rig.TenderWater, jet.Spec.CrackOpening, circuit.FixedWater);
            if (water > 0f)
                rig.OpenTenderValve(0);
            var now = Time.time;
            hands.Feed.Work(water, now);
            hands.Steam?.Work(steam, now);
            return true;
        }
    }
}
