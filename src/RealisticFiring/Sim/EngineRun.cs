using System;
using System.Linq;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;

namespace RealisticFiring.Sim
{
 internal sealed class EngineRun
    {
        /// <summary>The firebox's save key for the run; a save without it has none.</summary>
        internal const string SaveKey = "rfFiringRun";

        private const string OilKey = "oil", RunningKey = "running", DistanceKey = "m", SecondsKey = "s", FuelKey = "fuel",
            WaterKey = "water", ValveKey = "valves", SmokeKey = "smoke", LevelKey = "low",
            ParKey = "par", StoodKey = "stood", FireOutKey = "out", NextKey = "next", GlassKey = "glass";

        // The engine's boiler, looked for again this often, in s, until it is there.
        private const float LookAgain = 2f;

        private readonly FiringRun model = new FiringRun();
        private readonly bool oil;
        private Boiler boiler;
        private float lookIn;

        internal EngineRun(bool oil) => this.oil = oil;

        internal FiringRunState Report => model.Report;

        /// <summary>
        /// On the game simulating <paramref name="car"/>, once a sim tick.
        /// Contained here: thrown on into the firebox's tick, a failure would
        /// put its heat out (<see cref="Patches.TickGuard"/>).
        /// </summary>
        internal void Tick(TrainCar car, float delta, bool fireOn, float speed, float fuel, float smoke, float maxCombustionRate = 0f)
        {
            try
            {
                if (!Found(car, delta))
                    return;
                model.Step(delta, new FiringRunInputs
                {
                    FireOn = fireOn,
                    Speed = speed,
                    Fuel = fuel,
                    WaterRate = InjectorRig.TryGet(boiler, out var rig) ? rig.TenderDraw : InjectorRig.StockFeed(boiler),
                    ValveSteam = SafetyValveFit.Blowing(boiler),
                    Smoke = smoke,
                    WaterLevel = BoilerWaterRig.TryGet(boiler, out var water) ? water.TrueLevel : boiler.waterLevelReadOut.Value,
                    Par = RunPar.Tick(car, delta, fireOn, speed, maxCombustionRate),
                });
            }
            catch (Exception e)
            {
                Faults.Report("the firing report", car, e);
            }
        }

        private bool Found(TrainCar car, float delta)
        {
            if (boiler != null)
                return true;
            lookIn -= delta;
            if (lookIn > 0f)
                return false;
            lookIn = LookAgain;
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            boiler = flow?.OrderedSimComps?.OfType<Boiler>().FirstOrDefault();
            return boiler != null;
        }

        /// <summary>The engine stood through <paramref name="seconds"/> of a time skip, its fire out for the last <paramref name="fireOutFor"/> of them.</summary>
        internal void StandThroughSkip(double seconds, double fireOutFor) => model.StandThroughSkip(seconds, fireOutFor);

        /// <summary>On a game following the engine: the run as its simulating game has it.</summary>
        internal void Mirror(FiringRunState state) => model.Restore(state);

        internal void Save(JObject data)
        {
            var run = model.Report;
            var wait = model.Wait;
            if (!run.Any && !wait.Next.Any || !run.Valid || !wait.Valid)
                return;
            var saved = run.Any ? Written(run) : new JObject();
            saved[OilKey] = oil;
            if (run.Running || wait.Next.Any)
            {
                saved[StoodKey] = wait.Stood;
                saved[FireOutKey] = wait.FireOut;
                if (wait.Level.HasValue)
                    saved[GlassKey] = wait.Level.Value;
            }
            if (wait.Next.Any)
                saved[NextKey] = Written(wait.Next);
            data[SaveKey] = saved;
        }

        /// <summary>The saved run; none without one, with one that does not read, or with one from before a conversion between coal and oil.</summary>
        internal void Restore(JObject data)
        {
            var run = default(FiringRunState);
            var wait = default(FiringRunWait);
            if (data?[SaveKey] is JObject saved && Flag(saved, OilKey) == oil)
            {
                // Only a run begun: no figures of its own (a build before the wait was saved reads it as no run).
                var next = saved[NextKey] as JObject;
                if (next == null || saved[DistanceKey] != null)
                    run = Read(saved);
                wait = new FiringRunWait
                {
                    Stood = saved[StoodKey] != null ? Number(saved, StoodKey) : 0.0,
                    FireOut = saved[FireOutKey] != null ? Number(saved, FireOutKey) : 0.0,
                    Next = next != null ? Read(next) : default,
                    Level = saved[GlassKey] != null ? (float)Number(saved, GlassKey) : (float?)null,
                };
            }
            model.Restore(run, wait);
        }

        private static JObject Written(FiringRunState run)
        {
            var saved = new JObject
            {
                [RunningKey] = run.Running,
                [DistanceKey] = run.Distance,
                [SecondsKey] = run.Seconds,
                [FuelKey] = run.Fuel,
                [WaterKey] = run.Water,
                [ValveKey] = run.ValveSteam,
                [SmokeKey] = run.SmokeSeconds,
            };
            if (run.LevelRead)
                saved[LevelKey] = run.LowestLevel;
            if (run.Par > 0.0)
                saved[ParKey] = run.Par;
            return saved;
        }

        private static FiringRunState Read(JObject saved) => new FiringRunState
        {
            Any = true,
            Running = Flag(saved, RunningKey),
            Distance = Number(saved, DistanceKey),
            Seconds = Number(saved, SecondsKey),
            Fuel = Number(saved, FuelKey),
            Water = Number(saved, WaterKey),
            ValveSteam = Number(saved, ValveKey),
            SmokeSeconds = Number(saved, SmokeKey),
            LevelRead = saved[LevelKey] != null,
            LowestLevel = saved[LevelKey] != null ? (float)Number(saved, LevelKey) : 0f,
            Par = saved[ParKey] != null ? Number(saved, ParKey) : 0.0,
        };

        private static bool Flag(JObject saved, string key) => saved[key]?.Type == JTokenType.Boolean && (bool)saved[key];

        // Not a number where it is none, which the whole run is then dropped for.
        private static double Number(JObject saved, string key)
        {
            var token = saved[key];
            return token != null && (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) ? (double)token : double.NaN;
        }
    }
}
