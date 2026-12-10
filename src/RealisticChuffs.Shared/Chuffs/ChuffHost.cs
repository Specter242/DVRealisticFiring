using System;
using LocoSim.Implementations;
using RealisticChuffs.Core;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticChuffs
{
    /// <summary>
    /// What the chuffs need from the mod hosting them, Realistic Firing or
    /// Realistic Chuffs: which engines they take and voice, each engine's
    /// figures, the pressure on its pistons and its cut-off, whether another
    /// game simulates an engine, the player's settings, and its log.
    /// Realistic Firing answers from its own simulation; Realistic Chuffs from
    /// the game's ports and <see cref="ChuffEngines"/>.
    /// </summary>
    internal interface IChuffHost
    {
        /// <summary>The "Realistic chuffs" setting: off, the game plays its own.</summary>
        bool On { get; }

        /// <summary>The "Chuff volume, %" setting, 100 normal.</summary>
        float VolumePercent { get; }

        /// <summary>
        /// Whether another game simulates <paramref name="car"/>'s engine and this one follows it: on a Multiplayer
        /// guest, every car (the host simulates them); under DvMp, a car another player's game simulates.
        /// </summary>
        bool Follows(TrainCar car);

        /// <summary>Whether the chuffs take over <paramref name="engine"/>'s beats on <paramref name="car"/>.</summary>
        bool Takes(TrainCar car, ReciprocatingSteamEngine engine);

        /// <summary>Whether the synthesizer is heard on <paramref name="livery"/>.</summary>
        bool Voices(string livery);

        /// <summary><paramref name="livery"/>'s own figures for its exhaust.</summary>
        ChuffEngine Figures(string livery);

        /// <summary>The stacks <paramref name="livery"/> is given; 0 counts them on the car.</summary>
        int GivenStacks(string livery);

        /// <summary>The pressure on <paramref name="engine"/>'s pistons, on <paramref name="car"/>, bar absolute.</summary>
        float Chest(TrainCar car, ReciprocatingSteamEngine engine);

        /// <summary>
        /// Steam leaking out of <paramref name="engine"/>'s cylinders after cut-off (open cocks, blowing rings and
        /// valves), the diagram's leak (<see cref="Core.CylinderCycle.Leak"/>); 0 where the host doesn't work it out.
        /// </summary>
        float Leak(ReciprocatingSteamEngine engine);

        /// <summary>Steam blowing steadily past <paramref name="engine"/>'s worn rings and valves up the chimney, kg/s; 0 where the host doesn't work it out.</summary>
        float Blow(ReciprocatingSteamEngine engine);

        /// <summary><paramref name="engine"/>'s cut-off now, a share of the stroke.</summary>
        float Cutoff(ReciprocatingSteamEngine engine);

        /// <summary>A drifting engine's panting now, a share of a working beat; 0 when it isn't drifting.</summary>
        float Breath(TrainCar car, ReciprocatingSteamEngine engine);

        /// <summary>The wind's speed, m/s, and the air's humidity, 0 to 1, for how far the sound carries.</summary>
        float WindSpeed { get; }
        float Humidity { get; }

        /// <summary>Reports a failure at <paramref name="place"/>, once in a while.</summary>
        void Fault(string place, TrainCar car, Exception e);

        /// <summary>Runs a step of <paramref name="car"/>'s setup, logging its line or its failure; the car loads without it.</summary>
        void SetUp(TrainCar car, string what, Func<string> step);
    }

    /// <summary>The mod hosting the chuffs and its log, set by its entry point on load.</summary>
    internal static class ChuffHost
    {
        public static UnityModManager.ModEntry Mod;
        public static IChuffHost Current;

        /// <summary>Whether the realistic chuffs are on: never before a host is set.</summary>
        public static bool On => Current != null && Current.On;

        /// <summary>The player's chuff volume, a share: 0 to 2, 1 normal.</summary>
        public static float Volume => Current != null ? Mathf.Clamp(Current.VolumePercent, 0f, 200f) / 100f : 1f;

        public static bool Follows(TrainCar car) => Current != null && Current.Follows(car);

        public static void Fault(string place, TrainCar car, Exception e)
        {
            if (Current != null)
                Current.Fault(place, car, e);
            else
                Mod?.Logger.LogException(place, e);
        }
    }
}
