using System;
using System.Collections.Generic;

namespace RealisticFiring.Core
{
    /// <summary>What the next crew would find wrong with an engine as it stands: only what the sim keeps.</summary>
    public struct FiringFaults
    {
        /// <summary>Whether it burns oil: no ashpan or clinker, and its soot is in the flues.</summary>
        public bool Oil;

        /// <summary>The fire wants cleaning (<see cref="FiringAdvice.WantsCleaning"/>).</summary>
        public bool Clinker;

        /// <summary>The ashpan's fill, 0 to 1.</summary>
        public float Ashpan;

        /// <summary>Heat the tubes lose to soot, 0 to 1; on an oil burner how sooted the flues are.</summary>
        public float Soot;

        /// <summary>Heat the boiler loses to scale, 0 to 1.</summary>
        public float Scale;

        /// <summary>The gauge glass's passages choked, 0 to 1.</summary>
        public float GlassChoke;

        /// <summary>The tubes' and stays' leak wear, 0 to 1.</summary>
        public float Leaks;
    }

    /// <summary>The one thing a firing report picks out.</summary>
    public enum FiringTip
    {
        TooShort,
        Good,
        WaterLost,
        LowWater,
        SafetyValves,
        Smoke,
        Clinker,
        Ashpan,
        Soot,
        Scale,
        GlassChoke,
        Leaks,
    }

 public static class FiringReport
    {
        /// <summary>A run shorter than this, m, is not judged.</summary>
        public const double JudgedFrom = 500.0;

        /// <summary>Steam lost at the valves worth a word: this share of the water used, and at least so much, kg.</summary>
        public const double ValveShare = 0.02;
        public const double LeastValveSteam = 20.0;

        /// <summary>Heavy smoke worth a word: this share of the run, and at least so long, s.</summary>
        public const double SmokeShare = 0.05;
        public const double LeastSmoke = 60.0;

        /// <summary>The glass shown under this is empty as near as an eye tells.</summary>
        public const float GlassEmpty = 0.02f;

        // Soot and scale together marked as the Water page marks them; each is named from half of that.
        private const float FoulingWorth = 0.05f;

        // Tube leaks as the Water page starts to show them, and marks them to be acted on.
        private const float LeastLeak = 0.005f;
        private const float BadLeak = 0.25f;

        // No figure but the water's scores past this, so low water stands over them all.
        private const double MostScore = 3.0;

        public static bool Judged(FiringRunState run) => run.Distance >= JudgedFrom;

        /// <summary>The steam lost at the valves against what is let pass, 1 there; 0 under it.</summary>
        public static double ValveScore(FiringRunState run) =>
            run.ValveSteam < LeastValveSteam ? 0.0 : Score(run.ValveSteam / Math.Max(run.Water, 1.0) / ValveShare);

        /// <summary>The heavy smoke against what is let pass, 1 there; 0 under it.</summary>
        public static double SmokeScore(FiringRunState run) =>
            run.SmokeSeconds < LeastSmoke ? 0.0 : Score(run.SmokeSeconds / Math.Max(run.Seconds, 1.0) / SmokeShare);

        private static double Score(double value) => value < 1.0 ? 0.0 : Math.Min(MostScore, value);

        /// <summary>
        /// The worst of the run. <paramref name="glass"/> is its lowest water
        /// as the cab's glass shows it, 0 to 1; NaN when it was not read.
        /// </summary>
        public static FiringTip Tip(FiringRunState run, float glass, FiringFaults faults)
        {
            if (!Judged(run))
                return FiringTip.TooShort;
            if (glass <= GlassEmpty)
                return FiringTip.WaterLost;
            if (glass < FiringAdvice.LowGlass)
                return FiringTip.LowWater;
            var tip = FiringTip.Good;
            var worst = 0.0;
            // The run's own figures first: a fault may be an earlier crew's, so it must be worse to be the tip.
            Worse(FiringTip.SafetyValves, ValveScore(run), ref tip, ref worst);
            Worse(FiringTip.Smoke, SmokeScore(run), ref tip, ref worst);
            Worse(FiringTip.Clinker, Clinkered(faults) ? 1.5 : 0.0, ref tip, ref worst);
            Worse(FiringTip.Ashpan, AshpanFull(faults) ? faults.Ashpan / FiringAdvice.FullAshpan : 0.0, ref tip, ref worst);
            Worse(FiringTip.Leaks, Leaking(faults) ? 1.0 + faults.Leaks / BadLeak : 0.0, ref tip, ref worst);
            Worse(FiringTip.GlassChoke, Choked(faults) ? 1.0 + faults.GlassChoke : 0.0, ref tip, ref worst);
            Worse(FiringTip.Soot, !Sooted(faults) ? 0.0 : faults.Oil ? faults.Soot / FiringAdvice.SootedFlues : 1.0 + faults.Soot / FoulingWorth * 0.5, ref tip, ref worst);
            Worse(FiringTip.Scale, Scaled(faults) ? 1.0 + faults.Scale / FoulingWorth * 0.5 : 0.0, ref tip, ref worst);
            return tip;
        }

        private static void Worse(FiringTip what, double score, ref FiringTip tip, ref double worst)
        {
            score = Math.Min(MostScore, score);
            if (!(score > worst))
                return;
            worst = score;
            tip = what;
        }

        private static bool Clinkered(FiringFaults f) => !f.Oil && f.Clinker;
        private static bool AshpanFull(FiringFaults f) => !f.Oil && f.Ashpan >= FiringAdvice.FullAshpan;
        private static bool Fouled(FiringFaults f, float loss) => (f.Oil ? 0f : f.Soot) + f.Scale >= FoulingWorth && loss >= FoulingWorth * 0.5f;
        private static bool Sooted(FiringFaults f) => f.Oil ? f.Soot > FiringAdvice.SootedFlues : Fouled(f, f.Soot);
        private static bool Scaled(FiringFaults f) => f.Oil ? f.Scale >= FoulingWorth : Fouled(f, f.Scale);
        private static bool Choked(FiringFaults f) => f.GlassChoke >= GaugeGlassChoke.SluggishThreshold;
        private static bool Leaking(FiringFaults f) => f.Leaks >= LeastLeak;

        /// <summary>What is left for the next crew, in a few words each; null with nothing.</summary>
        public static string Left(FiringFaults faults)
        {
            var left = new List<string>();
            if (Clinkered(faults)) left.Add("clinker");
            if (AshpanFull(faults)) left.Add($"ashpan {Math.Round(faults.Ashpan * 100f):F0}% full");
            if (Sooted(faults)) left.Add(faults.Oil ? "sooted flues" : "sooted tubes");
            if (Scaled(faults)) left.Add("scale");
            if (Choked(faults)) left.Add("choked glass");
            if (Leaking(faults)) left.Add("leaking tubes");
            return left.Count > 0 ? string.Join(", ", left) : null;
        }

        /// <summary>The tip as the tablet says it, with its mark.</summary>
        public static Advice Say(FiringTip tip, float glass, bool oil)
        {
            switch (tip)
            {
                case FiringTip.TooShort:
                    return new Advice(AdviceLevel.Ok, "Too short a run to judge yet.");
                case FiringTip.WaterLost:
                    return new Advice(AdviceLevel.Act, "The water went out of sight in the glass. Feed earlier, before a climb, and never let it leave the glass.");
                case FiringTip.LowWater:
                    return new Advice(AdviceLevel.Act, $"The water fell to {Math.Round(glass * 100f):F0}% of the glass. Start feeding before it is under half.");
                case FiringTip.SafetyValves:
                    return new Advice(AdviceLevel.Watch, oil
                        ? "Steam was lost at the safety valves. Turn the firing valve down before you shut off, and feed while the pressure is high."
                        : "Steam was lost at the safety valves. Fire lighter before you shut off, and feed while the pressure is high.");
                case FiringTip.Smoke:
                    return new Advice(AdviceLevel.Watch, oil
                        ? "Long spells of heavy smoke. Give the fire more air or less oil, until the stack shows a light haze."
                        : "Long spells of heavy smoke. Fire less at a time, and crack the door after each round.");
                case FiringTip.Clinker:
                    return new Advice(AdviceLevel.Watch, "The fire is clinkered. Clean it before the engine goes out again.");
                case FiringTip.Ashpan:
                    return new Advice(AdviceLevel.Watch, "The ashpan is filling. Empty it on a service or shed track.");
                case FiringTip.Soot:
                    return new Advice(AdviceLevel.Watch, oil
                        ? "The flues are sooted. Sand them while the engine is working hard."
                        : "The tubes are sooted. Keep the smoke down, and work a clean fire hard to scour them.");
                case FiringTip.Scale:
                    return new Advice(AdviceLevel.Watch, "The boiler is scaled. Wash it out to remove half the scale, or use automatic service to remove it all.");
                case FiringTip.GlassChoke:
                    return new Advice(AdviceLevel.Watch, "The gauge glass is choked and reads late. Blow it through.");
                case FiringTip.Leaks:
                    return new Advice(AdviceLevel.Watch, "The tubes leak. Have them repaired, and warm a cold boiler gently.");
                default:
                    return new Advice(AdviceLevel.Ok, "A good run: nothing stands out to put right.");
            }
        }
    }
}
