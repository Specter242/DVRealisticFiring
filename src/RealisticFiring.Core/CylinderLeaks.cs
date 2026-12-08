using System;
using RealisticChuffs.Core;

namespace RealisticFiring.Core
{
    /// <summary>What sets the cylinders' leaks this tick.</summary>
    public struct LeakInputs
    {
        public int Cylinders;

        /// <summary>Bore and stroke, m.</summary>
        public float Bore;
        public float Stroke;

        /// <summary>The valve's events in this notch, and the clearance, a share of the swept volume.</summary>
        public ValveEvents Events;
        public float Clearance;

        /// <summary>The crank's turns a second (its sign is ignored).</summary>
        public float TurnsPerSecond;

        /// <summary>The steam in the cylinder under admission, bar absolute.</summary>
        public float Pressure;

        /// <summary>The steam's temperature at the cylinders, °C.</summary>
        public float SteamTemperature;

        /// <summary>The cylinder cocks' opening, 0 shut to 1 wide open.</summary>
        public float Cocks;

        /// <summary>The rings' and valves' wear, 0 tight to 1 blowing hard (<see cref="CylinderBlow"/>).</summary>
        public float Blow;
    }

 public readonly struct CylinderLeaks
    {
        /// <summary>
        /// One cock at each end of each cylinder: "a 'pair' will be understood to comprise two, and a 'set' four
        /// cocks" (Lunkenheimer's catalogue, 1906); "screwed into the bottom of a cylinder at each end" (The
        /// Locomotive Dictionary, 1906).
        /// </summary>
        public const int CocksPerEnd = 1;

        /// <summary>
        /// A cylinder cock's opening, m: ¾ in. "Cylinder cocks with a discharge opening not over ½ in. in diameter
        /// are still used" on 18-in. and larger cylinders (Mitchell, Railway Mechanical Engineer, July 1921, p. 434),
        /// and an improved steam-operated cock of 1937 was sold on "a large opening ... equivalent to the capacity of
        /// 1¼-in. pipe" (Railway Mechanical Engineer, March 1937, p. 123). No drawing of the S282's or the 8F's has
        /// been found; ¾ in. stands between the two, for every engine.
        /// </summary>
        public const float CockBore = 0.01905f;

        /// <summary>
        /// The opening, a share of the piston's area, that rings and valves worn right out pass: 0.15 %, 0.8 in² past a
        /// 26-in. piston, an engine blowing hard enough to be taken in for its rings.
        /// </summary>
        public const float FullBlow = 1.5e-3f;

        // Nozzle discharge, steam's adiabatic exponent, and its gas constant, J/(kg·K).
        private const double Discharge = 0.8;
        private const double Gamma = 1.3;
        private const double GasConstant = 461.5;

        // Below this the crank is as good as stopped: a stroke's share is bounded, the rates still run.
        private const float LeastTurns = 0.05f;
        private const float MostLeak = 4f;

        public CylinderLeaks(float cockLeak, float blowLeak, float cockRate, float blowRate)
        {
            CockLeak = cockLeak;
            BlowLeak = blowLeak;
            CockRate = cockRate;
            BlowRate = blowRate;
        }

        /// <summary>No leaks.</summary>
        public static CylinderLeaks None => default;

        /// <summary>Through the cocks after cut-off, for <see cref="CylinderCycle.Leak"/>.</summary>
        public float CockLeak { get; }

        /// <summary>Past the rings and valves after cut-off, for <see cref="CylinderCycle.Leak"/>.</summary>
        public float BlowLeak { get; }

        /// <summary>Both, for <see cref="CylinderCycle.Leak"/>.</summary>
        public float Leak => CockLeak + BlowLeak;

        /// <summary>Steam the open cocks draw from the chest while the valves admit, kg/s: to the air.</summary>
        public float CockRate { get; }

        /// <summary>Steam blowing past the rings and valves while the valves admit, kg/s: to the exhaust.</summary>
        public float BlowRate { get; }

        /// <summary>Of the steam leaked after cut-off, the share that blew to the exhaust; the rest went out the cocks.</summary>
        public float BlowShare => Leak > 0f ? BlowLeak / Leak : 0f;

        /// <summary>The leaks for these inputs.</summary>
        public static CylinderLeaks Of(LeakInputs at)
        {
            var cocks = Clamp01(at.Cocks);
            var blow = Clamp01(at.Blow);
            if (cocks <= 0f && blow <= 0f || !(at.Bore > 0f) || !(at.Stroke > 0f) || at.Cylinders <= 0)
                return None;
            var piston = Math.PI / 4.0 * at.Bore * at.Bore;
            var cockShare = cocks * CocksPerEnd * Math.PI / 4.0 * CockBore * CockBore / piston;
            var blowShare = blow * FullBlow;
            var temperature = Math.Max(373.15, (float.IsNaN(at.SteamTemperature) ? 100f : at.SteamTemperature) + 273.15);
            var speed = Math.Sqrt(GasConstant * temperature);

            // After cut-off: dm/m = −Cd·Ψ·√(RT)·A dt / V, with V = A_p·L·(s + clearance) and dt = dθ/(2π n).
            var turns = Math.Max(LeastTurns, Math.Abs(float.IsNaN(at.TurnsPerSecond) ? 0f : at.TurnsPerSecond));
            var perShare = Discharge * Choked * speed / (2.0 * Math.PI * turns * at.Stroke);
            var cockLeak = (float)Math.Min(MostLeak, perShare * cockShare);
            var blowLeak = (float)Math.Min(MostLeak, perShare * blowShare);

            // While the valve admits: the chest's steam through the opening, each cylinder having one end under
            // admission for its share of each half turn.
            var pressure = Math.Max(1f, float.IsNaN(at.Pressure) ? 1f : at.Pressure);
            var admitting = Math.Max(0.0, Math.Min(1.0, (at.Events.CutoffAngle - Math.Max(0f, at.Events.AdmissionAngle)) / Math.PI));
            var perArea = at.Cylinders * admitting * Flow(pressure * 1e5, 1e5, temperature) * piston;
            return new CylinderLeaks(cockLeak, blowLeak, (float)(perArea * cockShare), (float)(perArea * blowShare));
        }

        /// <summary>
        /// The steam reaching the blast pipe a second, kg/s: of <paramref name="strokeMass"/> kg admitted at each of
        /// <paramref name="strokesPerSecond"/>, what is left at release and what blew past after cut-off, and the
        /// blow while admitting. What left by the cocks is not there.
        /// </summary>
        public float Exhaust(float strokeMass, float strokesPerSecond, float retained)
        {
            var kept = Clamp01(retained);
            var perStroke = Math.Max(0f, strokeMass) * (kept + (1f - kept) * BlowShare);
            return Math.Max(0f, strokesPerSecond) * perStroke + BlowRate;
        }

        /// <summary>
        /// The steady blow to the exhaust, kg/s: what passes the rings and valves, against each beat's release.
        /// </summary>
        public float SteadyBlow(float strokeMass, float strokesPerSecond, float retained) =>
            Math.Max(0f, strokesPerSecond) * Math.Max(0f, strokeMass) * (1f - Clamp01(retained)) * BlowShare + BlowRate;

        // √γ (2/(γ+1))^((γ+1)/(2(γ−1))): a choked orifice's flow is A·p·this/√(RT).
        private static readonly double Choked = Math.Sqrt(Gamma) * Math.Pow(2.0 / (Gamma + 1.0), (Gamma + 1.0) / (2.0 * (Gamma - 1.0)));

        // Gas through an orifice from <paramref name="pressure"/> Pa to <paramref name="back"/>, kg/s per m² of opening.
        private static double Flow(double pressure, double back, double temperature)
        {
            if (!(pressure > back))
                return 0.0;
            var ratio = back / pressure;
            var critical = Math.Pow(2.0 / (Gamma + 1.0), Gamma / (Gamma - 1.0));
            if (ratio <= critical)
                return Discharge * pressure * Choked / Math.Sqrt(GasConstant * temperature);
            var term = Math.Pow(ratio, 2.0 / Gamma) - Math.Pow(ratio, (Gamma + 1.0) / Gamma);
            return Discharge * pressure * Math.Sqrt(2.0 * Gamma / ((Gamma - 1.0) * GasConstant * temperature) * Math.Max(0.0, term));
        }

        private static float Clamp01(float x) => float.IsNaN(x) ? 0f : Math.Max(0f, Math.Min(1f, x));
    }
}
