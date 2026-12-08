using System;

namespace RealisticChuffs.Core
{
 public sealed class ValveGear
    {
        /// <summary>Steam lap: the valve's overlap of the steam port in mid position.</summary>
        public float Lap { get; set; } = 1.5f;

        /// <summary>Lead: the steam port's opening at dead center, the same in every notch.</summary>
        public float Lead { get; set; } = 0.25f;

        /// <summary>Exhaust lap (negative for exhaust clearance); 0 is line and line.</summary>
        public float ExhaustLap { get; set; }

        /// <summary>The steam port's width: an opening past it passes no more steam.</summary>
        public float PortWidth { get; set; } = 2f;

        /// <summary>
        /// The events at <paramref name="cutoff"/> (a share of the stroke). The
        /// valve's displacement is A·sin θ + B·cos θ of the crank angle from
        /// dead center, B the lap and lead (fixed), A set by the reverser;
        /// the piston stands at (1 − cos θ)/2 of its stroke, as in the game.
        /// </summary>
        public ValveEvents Events(float cutoff)
        {
            var c = Math.Min(Math.Max(cutoff, 0.001), 0.999);
            var cutoffAngle = Math.Acos(1.0 - 2.0 * c);
            var b = Lap + Lead;
            var a = (Lap - b * Math.Cos(cutoffAngle)) / Math.Sin(cutoffAngle);
            var travel = Math.Sqrt(a * a + b * b);
            var phase = Math.Atan2(b, a);
            var admissionAngle = Math.Asin(Math.Min(1.0, Lap / travel)) - phase;
            var exhaust = Math.Asin(Math.Max(-1.0, Math.Min(1.0, ExhaustLap / travel)));
            var releaseAngle = Math.PI + exhaust - phase;
            var compressionAngle = 2.0 * Math.PI - exhaust - phase;
            var release = Math.Max(c, Math.Min(1.0, (1.0 - Math.Cos(releaseAngle)) / 2.0));
            var compression = Math.Max(0.0, Math.Min(1.0, (1.0 - Math.Cos(compressionAngle)) / 2.0));
            var events = new ValveEvents((float)c, (float)release, (float)compression, (float)admissionAngle, (float)cutoffAngle,
                (float)travel, (float)phase, Lap, PortWidth, 0f);
            return events.WithPortWindow();
        }
    }

    /// <summary>One face of a cylinder's valve events in a notch.</summary>
    public readonly struct ValveEvents
    {
        private const int WindowSteps = 24;

        private readonly float travel;
        private readonly float phase;
        private readonly float lap;
        private readonly float portWidth;

        public ValveEvents(float cutoff, float release, float compression, float admissionAngle, float cutoffAngle,
            float travel, float phase, float lap, float portWidth, float portWindow)
        {
            PortWindow = portWindow;
            Cutoff = cutoff;
            Release = release;
            Compression = compression;
            AdmissionAngle = admissionAngle;
            CutoffAngle = cutoffAngle;
            this.travel = travel;
            this.phase = phase;
            this.lap = lap;
            this.portWidth = portWidth;
        }

        /// <summary>Where steam is cut off, a share of the stroke.</summary>
        public float Cutoff { get; }

        /// <summary>Where the exhaust opens (release), a share of the stroke.</summary>
        public float Release { get; }

        /// <summary>The share of the return stroke left when the exhaust closes, compressing the cushion.</summary>
        public float Compression { get; }

        /// <summary>Crank angle where the steam port opens, radians from dead center (negative: before it, the lead).</summary>
        public float AdmissionAngle { get; }

        /// <summary>Crank angle at cut-off, radians from dead center.</summary>
        public float CutoffAngle { get; }

        /// <summary>Half the valve's travel in this notch, in the gear's units.</summary>
        public float HalfTravel => travel;

        /// <summary>Crank turns the steam port is open a stroke, lead included.</summary>
        public float AdmissionTurns => Math.Max(0f, CutoffAngle - AdmissionAngle) / (2f * (float)Math.PI);

        /// <summary>
        /// The admission in crank turns weighed by the port's opening: turns
        /// the port would be wide open to pass the same steam. Steam admitted
        /// a stroke is the open port's flow times this, over the turns a second.
        /// </summary>
        public float PortWindow { get; }

        /// <summary>The steam port's opening at a crank angle, a share of its width.</summary>
        public float Opening(float crankAngle)
        {
            var open = travel * Math.Sin(crankAngle + phase) - lap;
            return (float)Math.Min(1.0, Math.Max(0.0, open / portWidth));
        }

        /// <summary>
        /// The exhaust port's opening at a crank angle from this face's
        /// working dead center, a share of the port's width: shut until
        /// release, opening as the valve runs back, shut again by
        /// compression. The exhaust edge opens where the valve's
        /// displacement passes release's, so the exhaust lap drops out.
        /// </summary>
        public float ExhaustOpening(float crankAngle)
        {
            var release = Math.Acos(Math.Max(-1.0, Math.Min(1.0, 1.0 - 2.0 * Release)));
            var open = travel * (Math.Sin(release + phase) - Math.Sin(crankAngle + phase));
            return (float)Math.Min(1.0, Math.Max(0.0, open / portWidth));
        }

        internal ValveEvents WithPortWindow()
        {
            var span = CutoffAngle - AdmissionAngle;
            if (!(span > 0f))
                return this;
            var step = span / WindowSteps;
            var sum = 0.0;
            for (var i = 0; i < WindowSteps; i++)
                sum += Opening(AdmissionAngle + (i + 0.5f) * step);
            return new ValveEvents(Cutoff, Release, Compression, AdmissionAngle, CutoffAngle, travel, phase, lap, portWidth,
                (float)(sum * step / (2.0 * Math.PI)));
        }
    }

    /// <summary>
    /// A cylinder face's indicator diagram (absolute bar over the stroke's
    /// share): steam at the admission pressure to cut-off, expanding as
    /// p·Vⁿ to release, falling to the back pressure by the stroke's end; on
    /// the return, exhaust at the back pressure until the exhaust closes, then
    /// the cushion compressed into the clearance. Volumes include the
    /// clearance, a share of the swept volume.
    /// </summary>
    public readonly struct CylinderCycle
    {
        public CylinderCycle(ValveEvents events, float clearance, float exponent, float admission, float back, float leak = 0f)
        {
            Events = events;
            Clearance = clearance;
            Exponent = exponent;
            Admission = admission;
            Back = back;
            Leak = leak > 0f && !float.IsInfinity(leak) ? leak : 0f;
        }

        public ValveEvents Events { get; }
        public float Clearance { get; }
        public float Exponent { get; }
        public float Admission { get; }
        public float Back { get; }

        /// <summary>
        /// Steam leaking out of the working face from cut-off to release (open cylinder cocks, blowing rings and
        /// valves), as Realistic Firing's CylinderLeaks.Leak gives it: none at 0.
        /// </summary>
        public float Leak { get; }

        /// <summary>The pressure in the cylinder as the exhaust opens: what each beat carries up the stack.</summary>
        public float ReleasePressure => Expanded(Events.Release);

        /// <summary>Of the steam in the cylinder at cut-off, the share still in it at release; the rest leaked.</summary>
        public float Retained => Kept(Events.Release);

        /// <summary>Pressure on the working face at <paramref name="s"/> of its stroke.</summary>
        public float Working(float s)
        {
            if (s <= Events.Cutoff)
                return Admission;
            if (s <= Events.Release)
                return Expanded(s);
            var toe = Events.Release < 1f ? (s - Events.Release) / (1f - Events.Release) : 1f;
            return ReleasePressure + (Back - ReleasePressure) * Math.Min(1f, toe);
        }

        /// <summary>Pressure on a face in its return stroke, <paramref name="s"/> of the stroke from its own dead center.</summary>
        public float Returning(float s)
        {
            var k = Events.Compression;
            return s >= k ? Back : Back * (float)Math.Pow((k + Clearance) / (Math.Max(0f, s) + Clearance), Exponent);
        }

        /// <summary>
        /// Mean effective pressure: the working face's mean less the returning
        /// face's, in bar. The atmosphere acts on both and drops out.
        /// </summary>
        public float MeanEffectivePressure
        {
            get
            {
                var c = Events.Cutoff;
                var r = Events.Release;
                var k = Events.Compression;
                var cl = Clearance;
                var n = Exponent;
                var working = Admission * c
                              + (Leak > 0f ? LeakyExpansion() : Admission * Math.Pow(c + cl, n) * Integral(c, r))
                              + (ReleasePressure + Back) / 2.0 * (1.0 - r);
                var returning = Back * (1.0 - k) + Back * Math.Pow(k + cl, n) * Integral(0f, k);
                return (float)(working - returning);
            }
        }

        // The remaining steam expands as p·ρⁿ: its density falls with the volume and with what has leaked.
        private float Expanded(float s)
        {
            var expanded = Admission * Math.Pow((Events.Cutoff + Clearance) / (s + Clearance), Exponent);
            return (float)(Leak > 0f ? expanded * Math.Pow(Kept(s), Exponent) : expanded);
        }

        // The share of cut-off's steam left at s. A leak through an opening passes steam in proportion to the
        // cylinder's density (choked), so the steam falls as dm/m = −k dt/V; over the crank's angle θ, with the
        // piston at (1 − cos θ)/2, that is −Leak·∫ dθ/((1 − cos θ)/2 + clearance), in closed form.
        private float Kept(float s)
        {
            if (!(Leak > 0f) || s <= Events.Cutoff)
                return 1f;
            return (float)Math.Exp(-Leak * (Spread(Angle(s)) - Spread(Angle(Events.Cutoff))));
        }

        private static double Angle(float s) => Math.Acos(Math.Max(-1.0, Math.Min(1.0, 1.0 - 2.0 * s)));

        // ∫ dθ/(a − b cos θ) from 0, a = ½ + clearance, b = ½: 2/√(a² − b²) · atan(√((a + b)/(a − b)) tan(θ/2)).
        private double Spread(double theta)
        {
            var a = 0.5 + Math.Max(1e-3, Clearance);
            const double b = 0.5;
            var root = Math.Sqrt(a * a - b * b);
            var half = theta / 2.0;
            var atan = half >= Math.PI / 2.0 - 1e-9 ? Math.PI / 2.0 : Math.Atan(Math.Sqrt((a + b) / (a - b)) * Math.Tan(half));
            return 2.0 / root * atan;
        }

        // The working face's pressure integrated from cut-off to release with the leak, bar over the stroke's share.
        private double LeakyExpansion()
        {
            const int steps = 32;
            var c = Events.Cutoff;
            var r = Events.Release;
            if (!(r > c))
                return 0.0;
            var h = (r - c) / steps;
            var sum = (double)Expanded(c) + Expanded(r);
            for (var i = 1; i < steps; i++)
                sum += (i % 2 == 1 ? 4.0 : 2.0) * Expanded(c + i * h);
            return sum * h / 3.0;
        }

        // ∫ (s + clearance)^-n ds from a to b.
        private double Integral(float a, float b)
        {
            var low = a + Clearance;
            var high = b + Clearance;
            if (Math.Abs(Exponent - 1f) < 1e-4f)
                return Math.Log(high / low);
            var m = 1.0 - Exponent;
            return (Math.Pow(high, m) - Math.Pow(low, m)) / m;
        }
    }
}
