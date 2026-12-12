using System;
using System.Threading;

namespace RealisticFiring.Core
{
    /// <summary>
    /// How loud the stoker distributor jets hiss in the cab. Unlike the
    /// over-fire jets (which blow through side-wall tubes directly across the
    /// box), distributor jets sit beneath the firehole lip and are muffled when
    /// the door is shut, brightening noticeably when the door is cracked open
    /// to inspect the bed.
    /// </summary>
    public static class StokerJetHissLevel
    {
        /// <summary>Summed jet gauge pressure (five jets, bar) at a full working blow.</summary>
        public const float FullJetSumBar = 8f;

        /// <summary>Base cab volume at a full working blow with the door shut.</summary>
        public const float LoudestShut = 0.085f;

        /// <summary>Extra volume multiplier added when the fire door is wide open.</summary>
        public const float DoorOpenBoost = 0.65f;

        /// <summary>
        /// Volume (0 to <see cref="LoudestShut"/> × (1 + <see cref="DoorOpenBoost"/>))
        /// for the summed jet pressures in bar and the fire-door opening (0 to 1).
        /// </summary>
        public static float Volume(float jetPressureSumBar, float doorOpening)
        {
            if (float.IsNaN(jetPressureSumBar) || !(jetPressureSumBar > 0.01f))
                return 0f;
            var share = Math.Min(1f, jetPressureSumBar / FullJetSumBar);
            var door = Smoothing.Clamp01(Smoothing.Finite(doorOpening));
            return LoudestShut * share * (1f + DoorOpenBoost * door);
        }

        /// <summary>Pitch for the summed jet pressures in bar (subtle rise with stronger blow).</summary>
        public static float Pitch(float jetPressureSumBar)
        {
            var share = float.IsNaN(jetPressureSumBar) || jetPressureSumBar <= 0f
                ? 0f
                : Math.Min(1f, jetPressureSumBar / FullJetSumBar);
            return 1.05f + 0.2f * share;
        }
    }

    /// <summary>
    /// Live synthesized sound of a Standard-type two-cylinder mechanical stoker
    /// engine under the cab deck: four muffled exhaust puffs and iron crosshead
    /// thumps per revolution (so the crew hears screw cadence directly), plus a
    /// low conveyor/crusher rumble that deepens under heavy coal load. On a
    /// jam the rhythmic chugging stops dead, leaving only a faint stalled-steam
    /// strain while the throttle remains open.
    ///
    /// Thread-safe: the game thread updates parameters via <see cref="Set"/> and
    /// <see cref="Open"/>; the audio thread renders via <see cref="Fill"/>.
    /// </summary>
    public sealed class StokerVoice
    {
        /// <summary>Exhaust beats per revolution of a two-cylinder double-acting stoker engine.</summary>
        public const int BeatsPerRevolution = 4;

        /// <summary>Overall output level, calibrated to sit gently under the cab deck.</summary>
        public const float MasterLevel = 0.24f;

        private const double CabCutoffHz = 1150.0;
        private const double CabDirect = 0.30;
        private const double LevelTime = 0.04;
        private const double ParamTime = 0.06;
        private const double Silent = 1e-4;

        // Slight natural asymmetry across the four strokes of a revolution so
        // the two-cylinder engine sounds mechanical rather than metronomic.
        private static readonly float[] StrokeGain = { 1.00f, 0.87f, 0.96f, 0.83f };
        private static readonly float[] StrokePitch = { 1.00f, 0.94f, 1.04f, 0.91f };

        private readonly int sampleRate;
        private readonly double dt;
        private readonly double levelStep;
        private readonly double paramStep;
        private readonly double b0, b1, b2, a1, a2;

        // Shared game -> audio thread parameters.
        private float open;
        private float inCab = 1f;
        private float targetSpeed;
        private float targetRevsPerSec = 1.5f;
        private float targetLoad = 1f;
        private float targetStalledSteam;
        private int targetJammed;

        // Audio-thread state.
        private uint rng;
        private double opening;
        private double heardSpeed;
        private double heardLoad = 1.0;
        private double heardStall;
        private double beatPhase;
        private int beatIndex;
        private int beatsBegun;
        private double lastLevel;

        // Active beat envelope & pitched thump oscillator.
        private double puffEnv;
        private double puffDecay;
        private double thumpEnv;
        private double thumpPhase;
        private double thumpFreq;
        private double strokeGain = 1.0;

        // Simple one-pole filters for puff bandpass, rumble lowpass, crusher grit, and stall hiss.
        private double puffLp, puffHp;
        private double rumbleLp1, rumbleLp2;
        private double gritLp, gritHp;
        private double stallLp, stallHp;

        // Two-pole cab deck low-pass filter state.
        private double x1, x2, y1, y2;

        public StokerVoice(int sampleRate, uint seed = 1)
        {
            if (sampleRate < 8000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            this.sampleRate = sampleRate;
            dt = 1.0 / sampleRate;
            rng = seed == 0 ? 1u : seed;
            levelStep = 1.0 - Math.Exp(-dt / LevelTime);
            paramStep = 1.0 - Math.Exp(-dt / ParamTime);

            var w = 2.0 * Math.PI * CabCutoffHz / sampleRate;
            var alpha = Math.Sin(w) / (2.0 * Math.Sqrt(0.5));
            var a0 = 1.0 + alpha;
            b0 = (1.0 - Math.Cos(w)) / 2.0 / a0;
            b1 = (1.0 - Math.Cos(w)) / a0;
            b2 = b0;
            a1 = -2.0 * Math.Cos(w) / a0;
            a2 = (1.0 - alpha) / a0;
        }

        /// <summary>Whether the voice should sound, 0 or 1. When 0 and faded, <see cref="Fill"/> clears and sleeps.</summary>
        public float Open { get => Volatile.Read(ref open); set => Volatile.Write(ref open, value); }

        /// <summary>Whether the listener is in the cab (1) or outside (0).</summary>
        public float InCab { get => Volatile.Read(ref inCab); set => Volatile.Write(ref inCab, value); }

        /// <summary>Exhaust beats begun so far (audio thread counter, useful for tests and sync checks).</summary>
        public int BeatsBegun => Volatile.Read(ref beatsBegun);

        /// <summary>RMS level of the last filled block.</summary>
        public double LastLevel => Volatile.Read(ref lastLevel);

        /// <summary>
        /// Updates the stoker's live mechanical state from the simulation tick.
        /// </summary>
        public void Set(float speed, float revolutionsPerSecond, float enginePressure, float workingPressure, bool jammed)
        {
            var s = Smoothing.Clamp01(Smoothing.Finite(speed));
            var rps = Math.Max(0.1f, Math.Min(6f, Smoothing.Finite(revolutionsPerSecond, 1.5f)));
            var p = Math.Max(0f, Smoothing.Finite(enginePressure));
            var wp = Math.Max(0.2f, Smoothing.Finite(workingPressure, 2.5f));
            var load = s > 0.02f && !jammed
                ? Math.Max(0.45f, Math.Min(2.4f, p / (wp * s)))
                : 1f;
            var stall = jammed ? Math.Min(1f, p / 10f) : 0f;

            Volatile.Write(ref targetSpeed, jammed ? 0f : s);
            Volatile.Write(ref targetRevsPerSec, rps);
            Volatile.Write(ref targetLoad, load);
            Volatile.Write(ref targetStalledSteam, stall);
            Volatile.Write(ref targetJammed, jammed ? 1 : 0);
        }

        /// <summary>
        /// Multiplies interleaved <paramref name="data"/> by the synthesized stoker sound
        /// (preserving Unity's spatial attenuation and panning on a steady 1.0 source clip).
        /// </summary>
        public void Fill(float[] data, int channels)
        {
            if (data == null || channels < 1 || data.Length < channels)
                return;

            var wantOpen = Volatile.Read(ref open) > 0f ? 1.0 : 0.0;
            var spd = (double)Volatile.Read(ref targetSpeed);
            var rps = (double)Volatile.Read(ref targetRevsPerSec);
            var load = (double)Volatile.Read(ref targetLoad);
            var stall = (double)Volatile.Read(ref targetStalledSteam);
            var jammed = Volatile.Read(ref targetJammed) != 0;
            var cab = Volatile.Read(ref inCab) > 0f ? 1.0 : 0.0;

            var active = wantOpen > 0.0 && (spd > 0.002 || (jammed && stall > 0.02));
            var gateTarget = active ? 1.0 : 0.0;

            if (gateTarget == 0.0 && opening < Silent && puffEnv < Silent && thumpEnv < Silent)
            {
                opening = 0.0;
                heardSpeed = 0.0;
                heardStall = 0.0;
                Volatile.Write(ref lastLevel, 0.0);
                Array.Clear(data, 0, data.Length);
                return;
            }

            var frames = data.Length / channels;
            // Filter coefficients (one-pole approximations at current sampleRate).
            var puffLpA = OnePole(680.0);
            var puffHpA = OnePole(190.0);
            var rumbleA = OnePole(165.0);
            var gritLpA = OnePole(950.0);
            var gritHpA = OnePole(340.0);
            var stallLpA = OnePole(2400.0);
            var stallHpA = OnePole(900.0);
            var thumpDecay = Math.Exp(-dt / 0.028);

            var squares = 0.0;
            for (var f = 0; f < frames; f++)
            {
                opening += (gateTarget - opening) * levelStep;
                heardSpeed += (spd - heardSpeed) * paramStep;
                heardLoad += (load - heardLoad) * paramStep;
                heardStall += (stall - heardStall) * paramStep;

                var white = NextNoise();
                var sample = 0.0;

                if (heardSpeed > 0.002)
                {
                    var beatsPerSec = heardSpeed * rps * BeatsPerRevolution;
                    beatPhase += beatsPerSec * dt;
                    if (beatPhase >= 1.0)
                    {
                        beatPhase -= Math.Floor(beatPhase);
                        var idx = beatIndex & 3;
                        beatIndex = (idx + 1) & 3;
                        Volatile.Write(ref beatsBegun, beatsBegun + 1);

                        // Trigger a muffled exhaust puff + iron crosshead thump.
                        // Shorter decay as cadence rises so fast beats stay distinct.
                        var decaySec = Math.Max(0.032, Math.Min(0.085, 0.28 / Math.Max(1.0, beatsPerSec)));
                        puffDecay = Math.Exp(-dt / decaySec);
                        strokeGain = StrokeGain[idx] * (0.92 + 0.16 * NextUnit());
                        puffEnv = 1.0;
                        thumpEnv = 1.0;
                        thumpPhase = 0.0;
                        // Heavier load lowers pitch slightly and adds weight.
                        var loadPitch = 1.0 / (0.85 + 0.15 * heardLoad);
                        thumpFreq = 128.0 * StrokePitch[idx] * loadPitch * (0.94 + 0.14 * heardSpeed);
                    }

                    // Band-passed exhaust puff.
                    puffLp += (white - puffLp) * puffLpA;
                    puffHp += (puffLp - puffHp) * puffHpA;
                    var puffBand = puffLp - puffHp;
                    var loadWeight = 0.65 + 0.35 * Math.Min(2.0, heardLoad);
                    var speedPresence = 0.45 + 0.55 * Math.Sqrt(Math.Min(1.0, heardSpeed));
                    sample += puffBand * puffEnv * strokeGain * loadWeight * speedPresence * 0.95;

                    // Damped mechanical thump.
                    if (thumpEnv > 1e-4)
                    {
                        var freq = thumpFreq * (0.72 + 0.28 * thumpEnv);
                        thumpPhase += 2.0 * Math.PI * freq * dt;
                        sample += Math.Sin(thumpPhase) * thumpEnv * strokeGain * loadWeight * speedPresence * 0.34;
                    }

                    // Conveyor screw & coal-crusher rumble modulated at screw revolution cadence.
                    rumbleLp1 += (white - rumbleLp1) * rumbleA;
                    rumbleLp2 += (rumbleLp1 - rumbleLp2) * rumbleA;
                    gritLp += (white - gritLp) * gritLpA;
                    gritHp += (gritLp - gritHp) * gritHpA;
                    var gritBand = gritLp - gritHp;

                    var revAngle = ((beatIndex & 3) + beatPhase) * (0.5 * Math.PI);
                    var screwMod = 0.72 + 0.28 * Math.Sin(revAngle);
                    var rumbleLevel = Math.Sqrt(Math.Min(1.0, heardSpeed)) * (0.55 + 0.45 * Math.Min(2.0, heardLoad));
                    sample += rumbleLp2 * rumbleLevel * screwMod * 0.85;
                    sample += gritBand * rumbleLevel * screwMod * 0.22;
                }

                // Decay envelopes even if speed just dropped to zero (no abrupt cutoff click).
                if (puffEnv > 1e-5)
                    puffEnv *= puffDecay > 0.0 ? puffDecay : Math.Exp(-dt / 0.05);
                else
                    puffEnv = 0.0;
                if (thumpEnv > 1e-5)
                    thumpEnv *= thumpDecay;
                else
                    thumpEnv = 0.0;

                // Stalled steam hiss/strain when jammed with throttle open.
                if (heardStall > 0.005)
                {
                    stallLp += (white - stallLp) * stallLpA;
                    stallHp += (stallLp - stallHp) * stallHpA;
                    var stallBand = stallLp - stallHp;
                    sample += stallBand * heardStall * 0.28;
                }

                // Cab-floor muffling filter.
                var low = b0 * sample + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1;
                x1 = sample;
                y2 = y1;
                y1 = low;
                var muffled = (low + CabDirect * sample) / (1.0 + CabDirect);
                var shaped = sample + (muffled - sample) * cab;

                // Soft saturate and apply gate + master level.
                var outVal = Math.Tanh(shaped * 1.15) * opening * MasterLevel;
                squares += outVal * outVal;

                var fVal = (float)outVal;
                var baseIdx = f * channels;
                for (var c = 0; c < channels; c++)
                    data[baseIdx + c] *= fVal;
            }

            Volatile.Write(ref lastLevel, Math.Sqrt(squares / frames));
        }

        private double OnePole(double cutoffHz) =>
            1.0 - Math.Exp(-2.0 * Math.PI * Math.Min(cutoffHz, 0.45 * sampleRate) * dt);

        private double NextUnit()
        {
            var x = rng;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rng = x;
            return (x & 0x00FFFFFFu) / (double)0x01000000u;
        }

        private double NextNoise() => NextUnit() * 2.0 - 1.0;
    }
}
