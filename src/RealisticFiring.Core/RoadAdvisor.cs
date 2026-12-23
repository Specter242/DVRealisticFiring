using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
    /// <summary>One reading of the road for the player who fires, with what the automatic fireman judges it by.</summary>
    public struct RoadReading
    {
        public IReadOnlyList<RoadPoint> Road;
        public RoadReckoner Reckoner;

        /// <summary>The work heard, a share of full work.</summary>
        public float Work;

        /// <summary>The train, kg, and its speed, m/s.</summary>
        public float Mass, Speed;

        /// <summary>The grade under the train now; NaN where not known.</summary>
        public float GradeNow;

        /// <summary>How far ahead the fire is made ready, and the water, m; the stretch a grade is judged over, m.</summary>
        public float FireLead, WaterLead, Stretch;

        /// <summary>The gauge glass, 0 to 1.</summary>
        public float Glass;

        /// <summary>Since the last reading, s.</summary>
        public float Elapsed;
    }

 public sealed class RoadAdvisor
    {
        // Going back, each threshold is this much further on, in shares of
        // full work (or of the work now, for the top).
        private const float Margin = 0.1f;

        // Readings a change must stand for, and how far off, m, the place
        // read must be from the one counted down before it is taken instead.
        private const int Stands = 2;
        private const float Astray = 150f;

        // Starts of a stretch are tried this far apart, m. A stretch passes
        // before it lies wholly on the climb, or off it: the foot or top in
        // it is where the grade over this little of it does, m.
        private const float Step = 25f;
        private const float Bit = 50f;

        private enum Ahead { Nothing, Climb, Top }

        private Ahead shown, pending;
        private int pendingFor, astrayFor;
        private float distance;
        private bool near, wantsWater;

        /// <summary>Forgets the road: standing, off it, or no longer asked.</summary>
        public void Reset()
        {
            shown = pending = Ahead.Nothing;
            pendingFor = astrayFor = 0;
            near = wantsWater = false;
        }

        public void Read(RoadReading r)
        {
            if (r.Road == null || r.Reckoner == null || float.IsNaN(r.GradeNow))
            {
                Reset();
                return;
            }
            distance = Math.Max(0f, distance - Math.Abs(r.Speed) * Math.Max(0f, r.Elapsed));
            var found = Look(r, out var at);
            if (found == shown)
            {
                pendingFor = 0;
                astrayFor = shown != Ahead.Nothing && Math.Abs(at - distance) > Astray ? astrayFor + 1 : 0;
                if (astrayFor >= Stands)
                {
                    distance = at;
                    astrayFor = 0;
                }
            }
            else
            {
                pendingFor = found == pending ? pendingFor + 1 : 1;
                pending = found;
                if (pendingFor >= Stands)
                {
                    Reset();
                    shown = found;
                    distance = at;
                }
            }
            if (shown != Ahead.Climb)
                return;
            near |= distance <= r.FireLead;
            wantsWater = r.Glass < AutoFiremanBase.GlassBeforeWork - (wantsWater ? 0f : AutoFiremanBase.GlassBand);
        }

        /// <summary>What to say of it now, or null.</summary>
        public Advice? Say(DisplayUnits units = default)
        {
            switch (shown)
            {
                case Ahead.Top:
                    return new Advice(AdviceLevel.Watch, $"Top of the climb in {units.RoadDistance(distance)}: ease the firing.");
                case Ahead.Climb when near || wantsWater:
                    var todo = !near ? "fill the boiler" : wantsWater ? "build the fire and fill the boiler" : "build the fire";
                    return new Advice(AdviceLevel.Watch, $"Climb in {units.RoadDistance(distance)} as the switches are set: {todo}.");
                default:
                    return null;
            }
        }

        private Ahead Look(RoadReading r, out float at)
        {
            if (TopAhead(r, AutoFiremanBase.RoadFloor, out at)
                || shown == Ahead.Top && TopAhead(r, AutoFiremanBase.RoadFloor + Margin, out at))
                return Ahead.Top;
            if (ClimbAhead(r, AutoFiremanBase.SacrificeFromWork, out at)
                || shown == Ahead.Climb && ClimbAhead(r, AutoFiremanBase.SacrificeFromWork - Margin, out at))
                return Ahead.Climb;
            return Ahead.Nothing;
        }

        // The first stretch that takes more than this much work, not yet reached.
        private static bool ClimbAhead(RoadReading r, float work, out float at)
        {
            for (at = 0f; at <= r.WaterLead; at += Step)
            {
                var grade = RoadAhead.Grade(r.Road, at, at + r.Stretch);
                if (float.IsNaN(grade))
                    return false;
                if (WorkOn(r, grade) > work)
                {
                    var last = at + r.Stretch;
                    while (at < last && WorkOn(r, RoadAhead.Grade(r.Road, at, at + Bit)) <= work)
                        at += Step;
                    return at > 0f;
                }
            }
            return false;
        }

        // Working hard uphill, the nearest place from which the road, as far
        // as the fire is made ready for, takes no more than this share of the
        // work now; no nearer half of that way, as he eases then.
        private bool TopAhead(RoadReading r, float share, out float at)
        {
            at = 0f;
            var hard = AutoFiremanBase.HeavyWorkShare - (shown == Ahead.Top ? Margin : 0f);
            if (!(r.GradeNow > 0f) || !(r.Work > hard))
                return false;
            var found = float.NaN;
            for (var start = (float)Math.Floor(r.FireLead / Step) * Step; start >= 0f; start -= Step)
            {
                var grade = RoadAhead.Grade(r.Road, start, start + r.Stretch);
                if (float.IsNaN(grade) || Reckoned(r, grade) > share * r.Work)
                    break;
                found = start;
            }
            if (!(found <= 0.5f * r.FireLead))
                return false;
            at = found;
            while (at < found + r.Stretch && Reckoned(r, RoadAhead.Grade(r.Road, at, at + Bit)) > share * r.Work)
                at += Step;
            return at > 0f;
        }

        private static float Reckoned(RoadReading r, float grade) => r.Reckoner.WorkAt(r.Work, r.Mass, r.Speed, r.GradeNow, grade);

        // The work a stretch takes, by the change from the work heard, as he
        // reckons it, but no more than its own pull takes: coasting downhill
        // on the brake, the level after it is not a climb.
        private static float WorkOn(RoadReading r, float grade) => grade > 0f
            ? Math.Min(Reckoned(r, grade), r.Reckoner.WorkPerWatt * RoadReckoner.Pull(r.Mass, r.Speed, grade))
            : 0f;
    }
}
