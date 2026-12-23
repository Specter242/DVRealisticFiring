using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// The water and steam of a boiler a clock skip steps (<see cref="StandingEngine"/>):
    /// the game's own vessel in the game, so a skip ends on the same steam
    /// tables the ticks go on from.
    /// </summary>
    public interface IStandingBoiler
    {
        /// <summary>Absolute bar.</summary>
        float Pressure { get; }

        /// <summary>°C.</summary>
        float WaterTemperature { get; }

        /// <summary>Water and steam, kg.</summary>
        float Mass { get; }

        /// <summary>
        /// The water as a share of the boiler, standing level, as it is now:
        /// hot water swells, cold shrinks.
        /// </summary>
        float Level { get; }

        /// <summary>The same water's share were it hot at <paramref name="pressure"/>, absolute bar.</summary>
        float LevelAt(float pressure);

        void AddHeat(float joules);

        void RemoveSteam(float mass);

        void RemoveWater(float mass);

        /// <summary>Settles the pressure and temperature after heat or mass changed.</summary>
        void Settle();
    }

    /// <summary>The draft on a standing fire at one boiler pressure.</summary>
    public struct StandingDraft
    {
        /// <summary>Air drawn, kg/s.</summary>
        public float Air;

        /// <summary>The blower's steam out of the boiler, kg/s; none on a shed's line.</summary>
        public float BoilerSteam;
    }

    /// <summary>How an engine was left when the clock was skipped.</summary>
    public sealed class StandingConditions
    {
        /// <summary>The draft at a boiler pressure, absolute bar: the damper and blower as left.</summary>
        public Func<float, StandingDraft> Draft { get; set; } = _ => default;

        /// <summary>Null leaves the controls and the tender alone.</summary>
        public EngineWatch Watch { get; set; }

        /// <summary>The fire door, 0 shut to 1.</summary>
        public float Door { get; set; }

        /// <summary>The over-fire jets' valve, 0 shut to 1.</summary>
        public float Jets { get; set; }

        /// <summary>The boiler's heat loss to the air, W/K.</summary>
        public float ExteriorConductance { get; set; }

        /// <summary>The air it cools toward, °C.</summary>
        public float Ambient { get; set; } = 25f;

        /// <summary>The share of the fire's heat soot, scale and strained tubes keep from the water.</summary>
        public float HeatLost { get; set; }

        /// <summary>Water weeping from strained tubes at a pressure, kg/s; null for none.</summary>
        public Func<float, float> TubeLeak { get; set; }

        /// <summary>Where the safety valves hold the pressure, absolute bar.</summary>
        public float SafetyValve { get; set; } = float.PositiveInfinity;

        /// <summary>The crown sheet, as a level of the boiler.</summary>
        public float CrownSheet { get; set; }

        /// <summary>
        /// The level over the crown sheet for the water's level standing level,
        /// on the grade the engine stands on (<see cref="BoilerTilt"/>); null on the level.
        /// </summary>
        public Func<float, float> OverCrown { get; set; }
    }

    /// <summary>What became of an engine's fire over a clock skip.</summary>
    public enum StandingFire
    {
        /// <summary>Still in.</summary>
        In,

        /// <summary>Burned out for want of coal or air.</summary>
        BurnedOut,

        /// <summary>Died down with the water near the crown sheet (<see cref="StandingEngine"/>).</summary>
        LowWater,

        /// <summary>Shut off as the player left: an oil burner cannot be banked.</summary>
        ShutOff,
    }

    /// <summary>What a clock skip did to a standing engine.</summary>
    public struct StandingResult
    {
        public StandingFire Fire;

        /// <summary>Coal, or oil, burned, kg.</summary>
        public float Burned;

        /// <summary>Steam blown off at the safety valves, kg.</summary>
        public float BlownOff;

        /// <summary>When the fire went out, s into the skip; the whole skip when it is still in.</summary>
        public float FireLasted;

        /// <summary>Steps taken.</summary>
        public int Steps;

        /// <summary>How long it stood, s.</summary>
        public float Seconds;
    }

 public static class StandingEngine
    {
        /// <summary>The most of the burning coal a step burns.</summary>
        public const float BurnPerStep = 0.02f;

        /// <summary>The longest step with a fire in, s.</summary>
        public const float LongestStep = 30f;

        /// <summary>The longest step with the fire out, s: only cooling is left.</summary>
        public const float LongestCoolingStep = 120f;

        /// <summary>The longest step of an oil fire, s: its burner settles in a second or two.</summary>
        public const float LongestOilStep = 10f;

        /// <summary>Shorter than this no step is, s.</summary>
        public const float ShortestStep = 1f;

        /// <summary>The most steps a skip takes, whatever its length.</summary>
        public const int MostSteps = 4000;

        /// <summary>The least water over the crown sheet a fire is left burning under, as a level of the boiler.</summary>
        public const float LeastCover = 0.02f;

        // The safety valves' pressure is found to within this, bar.
        private const float PressureTolerance = 0.005f;

        /// <summary>
        /// Leaves <paramref name="fire"/>, a coal fire, over <paramref name="boiler"/>
        /// for <paramref name="seconds"/> of the game's clock.
        /// </summary>
        public static StandingResult Stand(float seconds, FireModel fire, BoilerMetal steel, IStandingBoiler boiler, StandingConditions left)
        {
            var result = new StandingResult { Fire = fire.FireOn ? StandingFire.In : StandingFire.BurnedOut };
            if (!(seconds > 0f) || float.IsInfinity(seconds))
                return result;
            result.Seconds = seconds;
            var water = new LeastWater(left);
            var watch = left.Watch;
            var gone = 0f;
            // The first step is the shortest, and each no more than twice the
            // last: a fire just loaded, or drawn up, shows no rate to go by yet.
            var rate = 0f;
            var last = 0.5f * ShortestStep;
            while (gone < seconds)
            {
                if (fire.FireOn || watch?.RaiseSteam == true)
                    watch?.Feed(boiler, left);
                if (watch != null && (fire.FireOn || watch.RaiseSteam) && !water.ShortIn(boiler))
                    watch.Tend(fire, boiler.Pressure, left.SafetyValve, seconds - gone, rate);
                if (fire.FireOn && water.ShortIn(boiler))
                    DieDown(fire.Extinguish, ref result);
                var burning = fire.FireOn;
                var step = burning
                    ? rate > 0f ? Math.Min(LongestStep, BurnPerStep * fire.BurningMass / rate) : LongestStep
                    : LongestCoolingStep;
                step = Bound(Math.Min(step, 2f * last), seconds, gone, result.Steps);
                last = step;
                var tended = watch != null && (watch.RaiseSteam || watch.Banked);
                var draft = !tended ? left.Draft(boiler.Pressure) : watch.Drawing ? watch.Open(boiler.Pressure) : watch.Shut(boiler.Pressure);
                var burned = fire.Step(step, new FireInputs
                {
                    AirFlow = draft.Air,
                    DoorOpening = tended ? 0f : left.Door,
                    // Raising steam 25 times faster is a shortcut for waiting,
                    // and a skip counts its hours in full.
                    StartupMultiplier = 1f,
                    BoilerTemperature = boiler.WaterTemperature,
                    JetOpening = tended ? 0f : left.Jets,
                    BoilerPressure = boiler.Pressure,
                });
                rate = fire.ConsumptionRate;
                result.Burned += burned;
                result.Steps++;
                gone += step;
                if (burning || fire.FireOn)
                    result.FireLasted = gone;
                if (fire.FireOn)
                    result.Fire = StandingFire.In;
                if (burning && !fire.FireOn && result.Fire == StandingFire.In)
                    result.Fire = StandingFire.BurnedOut;
                StepBoiler(step, fire.Heat, draft.BoilerSteam + fire.JetSteamFlow, steel, boiler, left, ref result);
            }
            // As the last step left it, too: the fire goes on burning in play from here.
            if (fire.FireOn) watch?.Feed(boiler, left);
            if (fire.FireOn && water.ShortIn(boiler))
                DieDown(fire.Extinguish, ref result);
            return result;
        }

        /// <summary>
        /// Leaves <paramref name="fire"/>, an oil fire, its burner as
        /// <paramref name="burner"/> gives it at each step from the boiler as it
        /// stands. <paramref name="drawn"/> is told the oil each step draws from the tender, kg.
        /// </summary>
        public static StandingResult Stand(float seconds, OilFire fire, Func<OilFireInputs> burner, Action<float> drawn,
            BoilerMetal steel, IStandingBoiler boiler, StandingConditions left)
        {
            var result = new StandingResult { Fire = fire.FireOn ? StandingFire.In : StandingFire.BurnedOut };
            if (!(seconds > 0f) || float.IsInfinity(seconds))
                return result;
            result.Seconds = seconds;
            var water = new LeastWater(left);
            var watch = left.Watch;
            var gone = 0f;
            while (gone < seconds)
            {
                watch?.Feed(boiler, left);
                if (fire.FireOn && water.ShortIn(boiler))
                    DieDown(fire.Extinguish, ref result);
                var burning = fire.FireOn;
                var inputs = burner();
                inputs.BoilerPressure = boiler.Pressure;
                var tend = watch != null && !water.ShortIn(boiler);
                if (watch != null && !tend)
                    result.Fire = StandingFire.LowWater;
                var draft = tend ? watch.Burner(fire, ref inputs, left.SafetyValve) : left.Draft(boiler.Pressure);
                var step = Bound(burning || tend && (watch.Drawing || watch.Heater > 0f) ? LongestOilStep : LongestCoolingStep, seconds, gone, result.Steps);
                inputs.AirFlow = draft.Air;
                inputs.DoorOpening = tend ? 0f : left.Door;
                inputs.Exhaust = 0f;
                inputs.BoilerTemperature = boiler.WaterTemperature;
                inputs.StartupMultiplier = 1f;
                // Without a watchman to light it, oil would gather in the pan.
                if (!burning && !tend)
                    inputs.FiringValve = inputs.Atomizer = inputs.Heater = 0f;
                var oil = fire.Step(step, inputs);
                drawn?.Invoke(oil);
                result.Burned += oil;
                result.Steps++;
                gone += step;
                if (burning || fire.FireOn)
                    result.FireLasted = gone;
                if (fire.FireOn)
                    result.Fire = StandingFire.In;
                if (burning && !fire.FireOn && result.Fire == StandingFire.In)
                    result.Fire = StandingFire.BurnedOut;
                var steam = fire.OnSteamLine ? 0f : fire.AtomizerSteam + fire.HeaterSteamUsed;
                StepBoiler(step, fire.Heat, draft.BoilerSteam + steam, steel, boiler, left, ref result);
            }
            if (fire.FireOn) watch?.Feed(boiler, left);
            if (fire.FireOn && water.ShortIn(boiler))
                DieDown(fire.Extinguish, ref result);
            return result;
        }

        private static void DieDown(Action extinguish, ref StandingResult result)
        {
            extinguish();
            result.Fire = StandingFire.LowWater;
        }

        /// <summary>
        /// Whether <paramref name="boiler"/>'s water is too low to leave a fire
        /// burning under its crown sheet with nobody there.
        /// </summary>
        public static bool ShortOfWater(IStandingBoiler boiler, StandingConditions left) => new LeastWater(left).ShortIn(boiler);

        // The least water a fire is left burning under, worked out once for a skip.
        private readonly struct LeastWater
        {
            private readonly float hot;
            private readonly float now;
            private readonly float working;

            public LeastWater(StandingConditions left)
            {
                hot = StandingLevel(left, left.CrownSheet + LowWaterAlarm.Margin);
                now = StandingLevel(left, left.CrownSheet + LeastCover);
                working = float.IsInfinity(left.SafetyValve) ? 1f : left.SafetyValve;
            }

            public bool ShortIn(IStandingBoiler boiler) =>
                boiler.Mass <= 0f
                || boiler.LevelAt(Math.Max(boiler.Pressure, working)) <= hot
                || boiler.Level <= now;

            // The water's level standing level that puts it at this level over the crown sheet.
            private static float StandingLevel(StandingConditions left, float overCrown)
            {
                if (left.OverCrown == null)
                    return overCrown;
                float low = 0f, high = 1f;
                for (var i = 0; i < 20; i++)
                {
                    var middle = 0.5f * (low + high);
                    if (left.OverCrown(middle) < overCrown)
                        low = middle;
                    else
                        high = middle;
                }
                return high;
            }
        }

        // Half the steps are the fire's to take as short as it needs; the rest
        // divide what is left, so a skip of any length ends.
        private static float Bound(float step, float seconds, float gone, int steps)
        {
            var left = seconds - gone;
            var least = steps < MostSteps / 2 ? ShortestStep : left / Math.Max(1, MostSteps - 1 - steps);
            return Math.Min(left, Math.Max(Math.Max(ShortestStep, least), Smoothing.Finite(step, ShortestStep)));
        }

        private static void StepBoiler(float dt, float fireHeat, float steam, BoilerMetal steel, IStandingBoiler boiler,
            StandingConditions left, ref StandingResult result)
        {
            if (!(boiler.Mass > 0f))
            {
                steel.Cool(dt, left.Ambient, left.ExteriorConductance);
                return;
            }
            var capacity = boiler.Mass * BoilerMetal.WaterHeat;
            // The cooling over the step from where it starts, the water and
            // steel falling together: exponential, so no step overshoots the air.
            var together = capacity + steel.HeatCapacity;
            var cooled = together * (boiler.WaterTemperature - left.Ambient)
                         * (1f - (float)Math.Exp(-Math.Max(0f, left.ExteriorConductance) * dt / together));
            boiler.AddHeat(Math.Max(0f, fireHeat) * (1f - Smoothing.Clamp01(left.HeatLost)) * dt - cooled);
            if (steam > 0f)
                boiler.RemoveSteam(Math.Min(steam * dt, boiler.Mass));
            if (left.TubeLeak != null)
                boiler.RemoveWater(Math.Max(0f, Math.Min(left.TubeLeak(boiler.Pressure) * dt, boiler.Mass)));
            boiler.Settle();
            if (boiler.Mass > 0f)
            {
                boiler.AddHeat(steel.Exchange(dt, boiler.WaterTemperature, boiler.Mass * BoilerMetal.WaterHeat));
                boiler.Settle();
            }
            BlowOff(boiler, left.SafetyValve, ref result);
        }

        // Steam let go until the pressure stands at the safety valves': by the
        // fall each kg made, found as it goes.
        private static void BlowOff(IStandingBoiler boiler, float valve, ref StandingResult result)
        {
            // Water at working pressure gives up some 7 g a kg for each bar.
            var perBar = 0.0073f * boiler.Mass;
            for (var i = 0; i < 12 && boiler.Mass > 0f && boiler.Pressure > valve + PressureTolerance; i++)
            {
                var before = boiler.Pressure;
                var steam = Math.Min(boiler.Mass, perBar * (before - valve));
                boiler.RemoveSteam(steam);
                boiler.Settle();
                result.BlownOff += steam;
                var fell = before - boiler.Pressure;
                if (fell > 0f)
                    perBar = steam / fell;
            }
        }
    }
}
