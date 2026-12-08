using System;

namespace RealisticFiring.Core
{
 public sealed class AirPumpLeaks
    {
        /// <summary>Gauge pressure, bar, at which the packing weeps its full.</summary>
        public const float FullWeepPressure = 10f;

        /// <summary>The packing's steady weep at full pressure, a share of a drain's.</summary>
        public const float WeepShare = 0.35f;

        /// <summary>Single strokes a second, idling and flat out (a 9½-in. pump's 20 to about 120 a minute).</summary>
        public const float SlowestStrokes = 0.35f;
        public const float FastestStrokes = 2f;

        /// <summary>A stroke's puff at its peak, a share of a gland's, idling and flat out.</summary>
        public const float IdlePuff = 0.3f;
        public const float FullPuff = 0.7f;

        /// <summary>The share of a stroke the puff lasts.</summary>
        public const float PuffLength = 0.3f;

        /// <summary>The cold blow at its hardest, a share of a gland's: about a
        /// quarter of job 4227's tenth of a cylinder cock (a small wet puff, not a jet).</summary>
        public const float ColdBlowShare = 0.8f;

        /// <summary>Seconds for a working pump to warm most of the way (1 − 1/e).</summary>
        public const float WarmUp = 45f;

        /// <summary>Seconds for a pump with no steam to cool most of the way.</summary>
        public const float CoolDown = 900f;

        /// <summary>Warmth under which a starting pump still blows water.</summary>
        public const float Warm = 0.95f;

        /// <summary>Gauge pressure, bar, under which there is no steam at the pump.</summary>
        public const float NoSteam = 0.3f;

        private bool started;

        /// <summary>Where the pump is in its stroke, 0 to 1.</summary>
        public float Phase { get; private set; }

        /// <summary>How warm its steam cylinder is, 0 (the air's) to 1 (its steam's).</summary>
        public float Warmth { get; private set; }

        /// <summary>Single strokes a second now; 0 standing.</summary>
        public float Strokes { get; private set; }

        /// <summary>The packing's steady weep, 0 to 1 of a drain's.</summary>
        public float Weep { get; private set; }

        /// <summary>The packing's puff now, 0 to 1 of a gland's.</summary>
        public float Puff { get; private set; }

        /// <summary>The drain's blow while it starts cold, 0 to 1 of a cylinder cock's.</summary>
        public float ColdBlow { get; private set; }

        /// <summary>
        /// Moves on <paramref name="dt"/> s: <paramref name="gauge"/> the
        /// steam's gauge pressure at the pump, bar; <paramref name="valveOpen"/>
        /// its steam valve; <paramref name="rate"/> how hard it pumps, 0 to 1
        /// of its full speed. The first call takes a pump found with steam
        /// as already warm, and one found without as cold.
        /// </summary>
        public void Update(float dt, float gauge, bool valveOpen, float rate)
        {
            if (float.IsNaN(gauge))
                gauge = 0f;
            if (float.IsNaN(rate))
                rate = 0f;
            dt = float.IsNaN(dt) ? 0f : Math.Max(0f, dt);
            rate = Math.Max(0f, Math.Min(1f, rate));
            var steam = valveOpen && gauge > NoSteam;
            if (!started)
            {
                started = true;
                Warmth = steam ? 1f : 0f;
            }
            var running = steam && rate > 0.01f;
            if (running)
                Warmth += (1f - Warmth) * (1f - (float)Math.Exp(-dt / WarmUp));
            else if (!steam)
                Warmth -= Warmth * (1f - (float)Math.Exp(-dt / CoolDown));
            Warmth = Math.Max(0f, Math.Min(1f, Warmth));

            Weep = steam ? WeepShare * Math.Min(1f, gauge / FullWeepPressure) : 0f;
            if (!running)
            {
                Strokes = 0f;
                Puff = 0f;
                ColdBlow = 0f;
                return;
            }
            Strokes = SlowestStrokes + (FastestStrokes - SlowestStrokes) * rate;
            Phase += Strokes * dt;
            Phase -= (float)Math.Floor(Phase);
            Puff = Pulse(Phase) * (IdlePuff + (FullPuff - IdlePuff) * rate) * Math.Min(1f, gauge / FullWeepPressure);
            ColdBlow = Warmth < Warm ? ColdBlowShare * (1f - Warmth / Warm) : 0f;
        }

        /// <summary>A stroke's puff by where it is in the stroke: sharp at the reversal, gone after <see cref="PuffLength"/>.</summary>
        public static float Pulse(float phase)
        {
            if (float.IsNaN(phase))
                return 0f;
            phase -= (float)Math.Floor(phase);
            if (phase >= PuffLength)
                return 0f;
            var t = 1f - phase / PuffLength;
            return t * t;
        }
    }

 public static class TurretLeaks
    {
        /// <summary>The weep with every valve shut, and with one open, a share of a drain's at full pressure.</summary>
        public const float Shut = 0.2f;
        public const float Open = 0.4f;

        /// <summary>The turret's weep, 0 to 1 of a drain's: <paramref name="gauge"/> the boiler's gauge pressure, bar.</summary>
        public static float Weep(float gauge, bool anyOpen)
        {
            if (float.IsNaN(gauge) || !(gauge > AirPumpLeaks.NoSteam))
                return 0f;
            return (anyOpen ? Open : Shut) * Math.Min(1f, gauge / AirPumpLeaks.FullWeepPressure);
        }
    }
}
