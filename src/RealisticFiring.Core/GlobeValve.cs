using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Installed flow characteristic of a locomotive cab globe valve.
    ///
    /// A real globe valve's flow versus stem lift <c>x</c> (0 shut to 1 wide
    /// open) is shaped by two physical effects:
    /// <list type="number">
    /// <item>The valve's <b>inherent flow coefficient</b> <c>c(x) = Cv(x)/Cv_max</c>:
    /// a conventional bevel/flat-disc globe valve opens curtain area rapidly
    /// right off the seat (quick-opening, <c>c(x) = x^p</c> with <c>p &lt; 1</c>),
    /// whereas a nickel-alloy tapered plug-disc throttling valve restricts flow
    /// finely at low lift (equal-percentage, <c>c(x) = (R^x - 1) / (R - 1)</c>).</item>
    /// <item><b>Series valve authority</b> with the downstream load (nozzles,
    /// stoker engine, feed pump) of conductance ratio <c>k = Cv_max / C_load</c>:
    /// <c>f(x) = c(x) * sqrt(1 + k^2) / sqrt(1 + k^2 * c(x)^2)</c>.</item>
    /// </list>
    /// Both profiles are smooth, strictly monotonic from 0 to 1, and have exact
    /// closed-form inverses (<see cref="LiftForFlow"/>) so the automatic fireman
    /// can dial a target flow directly.
    /// </summary>
    public sealed class GlobeValve
    {
        private enum InherentKind
        {
            EqualPercentage,
            PowerLaw,
        }

        /// <summary>
        /// Tapered plug-disc throttling globe valve (e.g. Crane / Lunkenheimer
        /// plug-seat throttling valves used on stoker engine throttles,
        /// individual stoker jets, and feed pump throttles): equal-percentage
        /// inherent curve (R = 16) in series with load authority (k = 2.0),
        /// yielding a smooth S-curve (~5 % flow at 10 % lift, ~15 % at 25 %,
        /// ~42 % at 50 %, ~76 % at 75 %, 100 % at full open).
        /// </summary>
        public static readonly GlobeValve PlugThrottling =
            new GlobeValve(InherentKind.EqualPercentage, rangeability: 16f, exponent: 1f, sizingRatio: 2.0f);

        /// <summary>
        /// Conventional bevel/flat-disc brass globe valve (used on stoker
        /// master jet, over-fire jets, and drifting valve): quick-opening
        /// inherent curve (p = 0.72) in series with choked nozzles (k = 1.35),
        /// yielding strong flow right off the seat (~31 % at 10 % lift, ~55 %
        /// at 25 %, ~79 % at 50 %, ~92 % at 75 %, 100 % at full open).
        /// </summary>
        public static readonly GlobeValve BevelDisc =
            new GlobeValve(InherentKind.PowerLaw, rangeability: 1f, exponent: 0.72f, sizingRatio: 1.35f);

        private readonly InherentKind kind;
        private readonly double rangeability;
        private readonly double logRangeability;
        private readonly double exponent;
        private readonly double k2;
        private readonly double rootOnePlusK2;

        private GlobeValve(InherentKind kind, float rangeability, float exponent, float sizingRatio)
        {
            this.kind = kind;
            this.rangeability = rangeability;
            logRangeability = rangeability > 1f ? Math.Log(rangeability) : 1.0;
            this.exponent = exponent;
            k2 = (double)sizingRatio * sizingRatio;
            rootOnePlusK2 = Math.Sqrt(1.0 + k2);
        }

        /// <summary>Installed flow fraction (0 to 1) at normalized stem lift <paramref name="lift"/> (0 to 1).</summary>
        public float Flow(float lift)
        {
            if (float.IsNaN(lift) || !(lift > 0f))
                return 0f;
            if (lift >= 1f)
                return 1f;
            var c = Inherent(lift);
            var f = c * rootOnePlusK2 / Math.Sqrt(1.0 + k2 * c * c);
            return (float)Math.Max(0.0, Math.Min(1.0, f));
        }

        /// <summary>Normalized stem lift (0 to 1) needed to obtain installed flow fraction <paramref name="flow"/> (0 to 1).</summary>
        public float LiftForFlow(float flow)
        {
            if (float.IsNaN(flow) || !(flow > 0f))
                return 0f;
            if (flow >= 1f)
                return 1f;
            double f = flow;
            var c = f / Math.Sqrt(1.0 + k2 * (1.0 - f * f));
            var x = InverseInherent(c);
            return (float)Math.Max(0.0, Math.Min(1.0, x));
        }

        private double Inherent(double x)
        {
            if (kind == InherentKind.EqualPercentage)
                return (Math.Pow(rangeability, x) - 1.0) / (rangeability - 1.0);
            return Math.Pow(x, exponent);
        }

        private double InverseInherent(double c)
        {
            if (kind == InherentKind.EqualPercentage)
                return Math.Log(1.0 + c * (rangeability - 1.0)) / logRangeability;
            return Math.Pow(c, 1.0 / exponent);
        }
    }
}
