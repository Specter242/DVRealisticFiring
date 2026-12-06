using System;
using System.Threading;
using RealisticChuffs.Core;

namespace RealisticFiring.Core
{
 public sealed class BoosterVoice
    {
        /// <summary>As loud at 10 mph and full steam as the recorded chuffs it stands in for.</summary>
        public const double Level = 1.0064;

 public const double OutsideGain = 1.4125;

        // The synthesizer's beat all but vanishes at the idling and cocks' pressure: raised by up to this, 20.6 dB, to
        // where the recorded chuffs stood idling, and by nothing from WholeAt up, bar absolute.
        public const double LowPressureGain = 10.7;
        public const double LowPressure = 3.4;
        public const double WholeAt = 12.0;

        private const double CabCutoff = 1200.0;
        private const double CabDirect = 0.45;
        private const double CabTime = 0.25;
        private const double LevelTime = 0.03;
        private const double Silent = 1e-4;

        private readonly ExhaustSynth synth;
        private readonly double levelStep, cabStep;
        private readonly double b0, b1, b2, a1, a2;
        private float open, inCab, turns, chest = 1f, cutoff = 0.75f;
        private float[] mono = new float[0];
        private ExhaustState last;
        private bool asleep = true;
        private double opening, cabShare, gain = 1.0;
        private double x1, x2, y1, y2;
        private double lastLevel;

        public BoosterVoice(BoosterSpec spec, int sampleRate, int seed)
        {
            synth = new ExhaustSynth(ExhaustOf(spec), Tuning(), sampleRate, seed);
            levelStep = 1.0 - Math.Exp(-1.0 / (sampleRate * LevelTime));
            cabStep = 1.0 - Math.Exp(-1.0 / (sampleRate * CabTime));
            var w = 2.0 * Math.PI * CabCutoff / sampleRate;
            var alpha = Math.Sin(w) / (2.0 * Math.Sqrt(0.5));
            var a0 = 1.0 + alpha;
            b0 = (1.0 - Math.Cos(w)) / 2.0 / a0;
            b1 = (1.0 - Math.Cos(w)) / a0;
            b2 = b0;
            a1 = -2.0 * Math.Cos(w) / a0;
            a2 = (1.0 - alpha) / a0;
        }

        /// <summary>The booster's cylinders, with a nozzle and pipe of its size (estimates).</summary>
        public static ExhaustSpec ExhaustOf(BoosterSpec spec) => new ExhaustSpec
        {
            Cylinders = 2,
            Bore = spec.CylinderBore,
            Stroke = spec.PistonStroke,
            Clearance = 0.12f,
            NozzleDiameter = 0.07f,
            ChimneyLength = 1.2f,
            ChimneyDiameter = 0.16f,
            Superheated = true,
            SteamTemperature = 260f,
            Gear = new ValveGear { Lap = 0.75f, Lead = 0.12f, ExhaustLap = 0f, PortWidth = 1.2f },
        };

        private static ExhaustTuning Tuning() => new ExhaustTuning
        {
            ThumpLevel = 0.012f,
            PassageTime = 0.012f,
            RoarLag = 0.012f,
            BodyLevel = 0.25f,
            BodyRise = 0.012f,
            RingPerBore = 0.35f,
        };

        /// <summary>Whether it sounds, 0 or 1; closed and faded it costs nothing.</summary>
        public float Open { get => Volatile.Read(ref open); set => Volatile.Write(ref open, value); }

        /// <summary>The listener in the engine's cab, 0 or 1.</summary>
        public float InCab { get => Volatile.Read(ref inCab); set => Volatile.Write(ref inCab, value); }

        /// <summary>The last block's RMS as made, before distance and panning.</summary>
        public double LastLevel => Volatile.Read(ref lastLevel);

        /// <summary>How it turns now, beats a second (four a turn), its inlet pressure, bar gauge, and its cut-off.</summary>
        public void Set(float beatsPerSecond, float inletPressure, float cutoffNow)
        {
            Volatile.Write(ref turns, Finite(beatsPerSecond) / 4f);
            Volatile.Write(ref chest, 1f + Finite(inletPressure));
            Volatile.Write(ref cutoff, cutoffNow);
        }

        /// <summary>The gain at an inlet pressure, bar absolute: 1 as the steam is shut off, when the last beats die away.</summary>
        public static double GainAt(double chest)
        {
            if (!(chest > 2.0))
                return 1.0;
            var reach = Math.Log(Math.Max(chest, LowPressure) / LowPressure) / Math.Log(WholeAt / LowPressure);
            return Math.Pow(LowPressureGain, 1.0 - Math.Min(1.0, reach));
        }

        /// <summary>Multiplies <paramref name="data"/>, interleaved, by the next samples.</summary>
        public void Fill(float[] data, int channels)
        {
            if (data == null || channels < 1 || data.Length < channels)
                return;
            var target = Open > 0f ? 1.0 : 0.0;
            if (target == 0.0 && opening < Silent)
            {
                opening = 0.0;
                asleep = true;
                lastLevel = 0.0;
                Array.Clear(data, 0, data.Length);
                return;
            }
            var frames = data.Length / channels;
            if (mono.Length < frames)
                mono = new float[frames];
            var state = new ExhaustState { TurnsPerSecond = Volatile.Read(ref turns), Cutoff = Volatile.Read(ref cutoff), Chest = Volatile.Read(ref chest) };
            var gainTarget = GainAt(state.Chest);
            if (asleep)
            {
                last = state;
                gain = gainTarget;
            }
            asleep = false;
            synth.Render(mono, 0, frames, last, state);
            last = state;
            var cabTarget = InCab > 0f ? 1.0 : 0.0;
            var squares = 0.0;
            for (var f = 0; f < frames; f++)
            {
                double x = mono[f];
                var low = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = x;
                y2 = y1;
                y1 = low;
                opening += (target - opening) * levelStep;
                cabShare += (cabTarget - cabShare) * cabStep;
                gain += (gainTarget - gain) * levelStep;
                var shadowed = (low + CabDirect * x) / (1.0 + CabDirect);
                var outside = x * OutsideGain;
                var heard = (outside + (shadowed - outside) * cabShare) * opening * gain * Level;
                squares += heard * heard;
                for (var c = 0; c < channels; c++)
                    data[f * channels + c] *= (float)heard;
            }
            Volatile.Write(ref lastLevel, Math.Sqrt(squares / frames));
        }

        private static float Finite(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, value);
    }
}
