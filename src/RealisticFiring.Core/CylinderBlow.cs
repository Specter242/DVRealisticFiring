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

 public const float PrimingShare = 0.05f;

        /// <summary>A kilometre's ordinary running: 1 % in 100 km.</summary>
        public const float PerKilometre = 1e-4f;

        // The game's own oil starvation: nothing above half full, all of it dry.
        internal const float DryFrom = 0.5f;

        /// <summary>The stock map's span, m: the rates above are set for its runs.</summary>
        public const float StockMapSpan = 16384f;

        /// <summary>The least pace a map can set: a map 10× the stock's span or more.</summary>
        public const float LeastMapPace = 0.1f;

        public float Wear { get; private set; }

 public static float MapPace(float span)
        {
            if (float.IsNaN(span) || float.IsInfinity(span) || span <= StockMapSpan)
                return 1f;
            return Math.Max(LeastMapPace, StockMapSpan / span);
        }

        /// <summary>The wear this tick's working adds, at <paramref name="pace"/> (<see cref="MapPace"/>).</summary>
        public static float Added(BlowInputs at, float pace = 1f)
        {
            var km = Math.Max(0f, Finite(at.Distance)) / 1000f;
            var dry = Math.Max(0f, Math.Min(1f, (DryFrom - Finite(at.Lubrication, 1f)) / DryFrom));
            var added = km * (PerKilometre + DryPerKilometre * dry)
                        + DriftShare * Math.Max(0f, Finite(at.DriftHarm))
                        + PrimingShare * Math.Max(0f, Finite(at.PrimingHarm));
            return added * Math.Max(0f, Math.Min(1f, Finite(pace, 1f)));
        }

        public void Step(BlowInputs at, float pace = 1f)
        {
            Wear = Math.Min(1f, Wear + Added(at, pace));
            Tally.Add(at, pace);
        }

        /// <summary>What the wear came from since the game loaded (#230), for the log.</summary>
        public BlowTally Tally { get; } = new BlowTally();

        /// <summary>The shed's repair of <paramref name="share"/> of the engine renews as much of the rings and valves.</summary>
        public void Repair(float share) => Wear *= 1f - Math.Max(0f, Math.Min(1f, Finite(share)));

        /// <summary>From a save, or the host's.</summary>
        public void Restore(float wear) => Wear = Math.Max(0f, Math.Min(1f, Finite(wear)));

        internal static float Finite(float x, float otherwise = 0f) => float.IsNaN(x) || float.IsInfinity(x) ? otherwise : x;
    }

 public sealed class BlowTally
    {
        public float Running { get; private set; }
        public float Dry { get; private set; }
        public float Drift { get; private set; }
        public float Priming { get; private set; }
        public float Kilometres { get; private set; }
        public float LowestLubrication { get; private set; } = 1f;

        public float Total => Running + Dry + Drift + Priming;

        public void Add(BlowInputs at, float pace = 1f)
        {
            var p = Math.Max(0f, Math.Min(1f, CylinderBlow.Finite(pace, 1f)));
            var km = Math.Max(0f, CylinderBlow.Finite(at.Distance)) / 1000f;
            var lubrication = CylinderBlow.Finite(at.Lubrication, 1f);
            var dry = Math.Max(0f, Math.Min(1f, (CylinderBlow.DryFrom - lubrication) / CylinderBlow.DryFrom));
            Running += km * CylinderBlow.PerKilometre * p;
            Dry += km * CylinderBlow.DryPerKilometre * dry * p;
            Drift += CylinderBlow.DriftShare * Math.Max(0f, CylinderBlow.Finite(at.DriftHarm)) * p;
            Priming += CylinderBlow.PrimingShare * Math.Max(0f, CylinderBlow.Finite(at.PrimingHarm)) * p;
            Kilometres += km;
            if (km > 0f)
                LowestLubrication = Math.Min(LowestLubrication, lubrication);
        }

        /// <summary>One line: each cause's wear, points of a percent, then the distance and the lowest oil.</summary>
        public string Line() =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "running {0:F2}%, short of oil {1:F2}%, drifting {2:F2}%, priming {3:F2}% over {4:F1} km; lowest lubrication {5:F2}",
                Running * 100f, Dry * 100f, Drift * 100f, Priming * 100f, Kilometres, LowestLubrication);
    }
}
