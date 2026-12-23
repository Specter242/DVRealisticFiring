using System;

namespace RealisticFiring.Core
{
    /// <summary>What a run's figures are added up from each sim tick.</summary>
    public struct FiringRunInputs
    {
        public bool FireOn;

        /// <summary>The engine's speed, m/s, either way.</summary>
        public float Speed;

        /// <summary>Coal burned or oil drawn this tick, in firebox kg.</summary>
        public float Fuel;

        /// <summary>Water the injectors and feed pump take from the tender, fed and spilled, kg/s.</summary>
        public float WaterRate;

        /// <summary>Steam blowing off at the safety valves, kg/s.</summary>
        public float ValveSteam;

        /// <summary>The stack's soot against black smoke's, as the smoke fee reads it (<see cref="SmokeNuisance.HeavySoot"/>).</summary>
        public float Smoke;

        /// <summary>The boiler's true water level at the backhead: a choked or foaming glass would hide low water.</summary>
        public float WaterLevel;

        /// <summary>Par fuel accrued this tick, in firebox kg; 0 when no par is reckoned.</summary>
        public float Par;
    }

    /// <summary>
    /// One engine's current or last run, to save it and to mirror it to a
    /// multiplayer guest. Plain fields, sent one by one in this order.
    /// </summary>
    public struct FiringRunState
    {
        /// <summary>Whether there is a run to report at all.</summary>
        public bool Any;

        /// <summary>Whether it is still going.</summary>
        public bool Running;

        /// <summary>m.</summary>
        public double Distance;

        /// <summary>s.</summary>
        public double Seconds;

        /// <summary>Coal burned or oil drawn, in firebox kg.</summary>
        public double Fuel;

        /// <summary>Water taken from the tender, kg.</summary>
        public double Water;

        /// <summary>Steam lost at the safety valves, kg.</summary>
        public double ValveSteam;

        /// <summary>Time under heavy smoke, s.</summary>
        public double SmokeSeconds;

        /// <summary>Whether <see cref="LowestLevel"/> has been read.</summary>
        public bool LevelRead;

        /// <summary>The lowest water, as a level of the boiler: shown on the cab's own glass scale.</summary>
        public float LowestLevel;

 public double Par;

        /// <summary>Whether every figure is a number and none under 0.</summary>
        public bool Valid => Amount(Distance) && Amount(Seconds) && Amount(Fuel) && Amount(Water) && Amount(ValveSteam) && Amount(SmokeSeconds)
                             && Amount(Par)
                             && !float.IsNaN(LowestLevel) && !float.IsInfinity(LowestLevel);

        private static bool Amount(double value) => value >= 0.0 && !double.IsInfinity(value);
    }

    /// <summary>
    /// What a run waits on, saved with it and not mirrored: without it a reload
    /// gave an engine that had stood four minutes five more, and lost a run
    /// that had not yet gone <see cref="FiringRun.CountsFrom"/>.
    /// </summary>
    public struct FiringRunWait
    {
        /// <summary>How long the engine has stood, s.</summary>
        public double Stood;

        /// <summary>How long its fire has been out, s.</summary>
        public double FireOut;

        /// <summary>A run begun and not yet long enough to take the last one's place.</summary>
        public FiringRunState Next;

        /// <summary>The water as it is read, smoothed; null before the first reading.</summary>
        public float? Level;

        /// <summary>Whether every figure is a number and none under 0.</summary>
        public bool Valid => Stood >= 0.0 && !double.IsInfinity(Stood) && FireOut >= 0.0 && !double.IsInfinity(FireOut) && Next.Valid
            && !(Level is float level && (float.IsNaN(level) || float.IsInfinity(level)));
    }

 public sealed class FiringRun
    {
        /// <summary>Moving, m/s: a coupling's nudge is less.</summary>
        public const float Moving = 0.5f;

        /// <summary>A run ends once the engine has stood this long, s: longer than a station stop or a signal.</summary>
        public const double StandingEnds = 300.0;

        /// <summary>A run ends once its fire has been out this long, s: an oil fire relit off the brick goes on.</summary>
        public const double FireOutEnds = 60.0;

        /// <summary>A new run takes the last one's place once it has gone this far, m.</summary>
        public const double CountsFrom = 50.0;

        // A tick longer than this, s, is no tick of the sim's; a speed past this, m/s, no engine's.
        private const double MostTick = 1.0;
        private const float MostSpeed = 100f;

        // The glass is read over a few seconds, as an eye does: a car set down askew throws the level for a tick.
        private const double GlassTime = 3.0;

        private FiringRunState report;
        private FiringRunState next;
        private double stood;
        private double fireOut;
        private float level = float.NaN;

        /// <summary>The current run, or the last.</summary>
        public FiringRunState Report => report;

        /// <summary>What the run waits on, to save with it.</summary>
        public FiringRunWait Wait => new FiringRunWait { Stood = stood, FireOut = fireOut, Next = next, Level = float.IsNaN(level) ? (float?)null : level };

        public void Step(double dt, FiringRunInputs inputs)
        {
            if (!(dt > 0.0) || dt > MostTick)
                return;
            var speed = Math.Abs(inputs.Speed);
            if (!(speed <= MostSpeed))
                speed = 0f;
            var moving = speed > Moving;
            if (!report.Running && !next.Running)
            {
                if (!moving || !inputs.FireOn)
                    return;
                next = new FiringRunState { Any = true, Running = true };
                stood = fireOut = 0.0;
                level = float.NaN;
            }
            stood = moving ? 0.0 : stood + dt;
            fireOut = inputs.FireOn ? 0.0 : fireOut + dt;
            Look(dt, inputs.WaterLevel);
            if (report.Running)
                Add(ref report, dt, moving ? speed : 0f, inputs);
            else
            {
                Add(ref next, dt, moving ? speed : 0f, inputs);
                if (next.Distance >= CountsFrom)
                {
                    report = next;
                    next = default;
                }
            }
            EndIfDone();
        }

        /// <summary>
        /// The game's clock skipped <paramref name="seconds"/> with the engine
        /// standing, its fire out for the last <paramref name="fireOutFor"/> of
        /// them: it stood them, and nothing is added to the run.
        /// </summary>
        public void StandThroughSkip(double seconds, double fireOutFor = 0.0)
        {
            if (!(seconds > 0.0) || !report.Running && !next.Running)
                return;
            stood += seconds;
            // Out only at the end of it, the fire burned in it: that long, whatever went before.
            fireOut = fireOutFor >= seconds - 0.01 ? fireOut + seconds : Math.Max(0.0, fireOutFor);
            EndIfDone();
        }

        private void EndIfDone()
        {
            if (stood < StandingEnds && fireOut < FireOutEnds)
                return;
            report.Running = false;
            next = default;
        }

        private void Look(double dt, float seen)
        {
            if (float.IsNaN(seen) || float.IsInfinity(seen))
                return;
            level = float.IsNaN(level) ? seen : level + (seen - level) * (float)Math.Min(1.0, dt / GlassTime);
        }

        private void Add(ref FiringRunState run, double dt, float speed, FiringRunInputs inputs)
        {
            run.Seconds += dt;
            run.Distance += speed * dt;
            run.Fuel += Amount(inputs.Fuel);
            run.Par += Amount(inputs.Par);
            run.Water += Amount(inputs.WaterRate) * dt;
            run.ValveSteam += Amount(inputs.ValveSteam) * dt;
            if (inputs.FireOn && inputs.Smoke >= SmokeNuisance.HeavySoot)
                run.SmokeSeconds += dt;
            if (float.IsNaN(level) || run.LevelRead && level >= run.LowestLevel)
                return;
            run.LevelRead = true;
            run.LowestLevel = level;
        }

        // Nothing for a NaN, an infinity, or less than nothing.
        private static double Amount(float value) => value > 0f && !float.IsInfinity(value) ? value : 0.0;

        /// <summary>
        /// Takes a saved run, or another game's as it is mirrored here; a
        /// damaged one, or none, leaves no run. False for a damaged one. A
        /// damaged <paramref name="wait"/> is left out, and the run kept.
        /// </summary>
        public bool Restore(FiringRunState state, FiringRunWait wait = default)
        {
            var good = state.Valid;
            report = good && state.Any ? state : default;
            if (!good || !wait.Valid)
                wait = default;
            next = wait.Next.Any && wait.Next.Running && !report.Running ? wait.Next : default;
            stood = wait.Stood;
            fireOut = wait.FireOut;
            level = wait.Level ?? float.NaN;
            return good;
        }
    }
}
