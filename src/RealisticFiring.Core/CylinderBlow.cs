using System;

namespace RealisticFiring.Core
{
    /// <summary>How the engine was worked this tick, as its rings and valves feel it.</summary>
    public struct BlowInputs
    {
        /// <summary>Metres run this tick.</summary>
        public float Distance;

        /// <summary>The cylinders' oil, 0 dry to 1 full (the game's lubrication).</summary>
        public float Lubrication;

        /// <summary>
        /// Drifting's harm this tick, a share of the engine's health (<see cref="Drifting.Wear(float, float, float, DriftState)"/>
        /// times the tick): hooked up with the throttle shut, the pistons draw smokebox grit and ash in.
        /// </summary>
        public float DriftHarm;

        /// <summary>
        /// What water in the cylinders with the cocks shut added this tick to the game's own meter that cracks them
        /// (its water a share times its damage a beat times the beats).
        /// </summary>
        public float PrimingHarm;
    }

 public sealed class CylinderBlow
    {
        /// <summary>Wear at full blow, a share of the engine's health (as the superheater's elements).</summary>
        public const float EngineWearWeight = 0.10f;

        /// <summary>A kilometre with the cylinders dry: their oil is what keeps the rings and valves.</summary>
        public const float DryPerKilometre = 0.02f;

        /// <summary>Of drifting's harm, the rings' and valves' share, as wear: twice it.</summary>
        public const float DriftShare = 2f;

        /// <summary>Of priming's harm to the game's meter, as wear: half.</summary>
        public const float PrimingShare = 0.5f;

        /// <summary>A kilometre's ordinary running: 1 % in 100 km.</summary>
        public const float PerKilometre = 1e-4f;

        // The game's own oil starvation: nothing above half full, all of it dry.
        private const float DryFrom = 0.5f;

        public float Wear { get; private set; }

        /// <summary>The wear this tick's working adds.</summary>
        public static float Added(BlowInputs at)
        {
            var km = Math.Max(0f, Finite(at.Distance)) / 1000f;
            var dry = Math.Max(0f, Math.Min(1f, (DryFrom - Finite(at.Lubrication, 1f)) / DryFrom));
            return km * (PerKilometre + DryPerKilometre * dry)
                   + DriftShare * Math.Max(0f, Finite(at.DriftHarm))
                   + PrimingShare * Math.Max(0f, Finite(at.PrimingHarm));
        }

        public void Step(BlowInputs at) => Wear = Math.Min(1f, Wear + Added(at));

        /// <summary>The shed's repair of <paramref name="share"/> of the engine renews as much of the rings and valves.</summary>
        public void Repair(float share) => Wear *= 1f - Math.Max(0f, Math.Min(1f, Finite(share)));

        /// <summary>From a save, or the host's.</summary>
        public void Restore(float wear) => Wear = Math.Max(0f, Math.Min(1f, Finite(wear)));

        private static float Finite(float x, float otherwise = 0f) => float.IsNaN(x) || float.IsInfinity(x) ? otherwise : x;
    }
}
