using System;

namespace RealisticFiring.Core
{
 public struct FiremanState
    {
        // What each may be at most, well past any engine's: past these a
        // state is damaged (<see cref="Valid"/>), and one is sent within them.
        public const float MostPressure = 100f;
        public const float MostSteam = 1000f;
        public const float MostGlass = 10f;
        public const float MostTrim = 10f;
        public const float MostCoal = 100000f;
        public const int MostRound = 100;
        public const float MostSolids = 1000000f;

        // Every fireman's.
        public float CallLeft;
        public float PressureTarget;
        public float PlannedSteam;
        public float GlassTarget;
        public float Trim;
        public bool OnPump;
        public bool BlowingDown;
        public bool BlowingGlass;

        /// <summary>Whether the oil fireman's fields below are the ones set, or the coal fireman's.</summary>
        public bool Oil;

        // The coal fireman's.
        public float CoalTarget;
        public float SmokeTrim;
        public int RoundLeft;
        public bool Raking;
        public bool Stoking;
        public bool WaitingOnSmoke;
        public bool EasingOnSmoke;
        public bool SmokeLimited;
        public bool DriftDraft;

        // The oil fireman's.
        public float Valve;
        public float LeastFire;
        public bool StackBlack;
        public bool StackClear;

        // Of what he read.
        public float SafetyValve;
        public float Solids;
        public InjectorState Injector;
        public FeedPumpState Pump;
        public bool HasStoker;
        public bool StokerJammed;
        public bool StokerTableLoaded;

        // Of what he did.
        public float StokerThrottle;
        public float LeftFrontJet;
        public float RightFrontJet;
        public float LeftBackJet;
        public float RightBackJet;
        public float Atomizer;
        public float Heater;

        /// <summary>His <see cref="FiremanNotice"/> flags, as a number: several at once are no one value of the enum.</summary>
        public int Notices;

        private const int AllNotices = (int)(FiremanNotice.CleanFire | FiremanNotice.EmptyAshpan | FiremanNotice.LowWater
            | FiremanNotice.TenderWaterOut | FiremanNotice.TenderCoalOut | FiremanNotice.FireOut | FiremanNotice.ColdOil
            | FiremanNotice.NoSand | FiremanNotice.HotOil);

        /// <summary>Whether every field is a number within its bounds, and each enum one of its values.</summary>
        public bool Valid =>
            Within(CallLeft, 0f, AutoFiremanBase.CallTime) && Within(PressureTarget, 0f, MostPressure)
            && Within(PlannedSteam, 0f, MostSteam) && Within(GlassTarget, -MostGlass, MostGlass) && Within(Trim, 0f, MostTrim)
            && Within(CoalTarget, 0f, MostCoal) && Share(SmokeTrim) && RoundLeft >= 0 && RoundLeft <= MostRound
            && Share(Valve) && Share(LeastFire)
            && Within(SafetyValve, 0f, MostPressure) && Within(Solids, 0f, MostSolids)
            && Enum.IsDefined(typeof(InjectorState), Injector) && Enum.IsDefined(typeof(FeedPumpState), Pump)
            && Share(StokerThrottle) && Share(LeftFrontJet) && Share(RightFrontJet) && Share(LeftBackJet) && Share(RightBackJet)
            && Share(Atomizer) && Share(Heater) && (Notices & ~AllNotices) == 0;

        /// <summary>The state with every figure brought within its bounds (one that is no number to 0), so a guest takes it.</summary>
        internal FiremanState Bounded()
        {
            var s = this;
            s.CallLeft = Bound(CallLeft, 0f, AutoFiremanBase.CallTime);
            s.PressureTarget = Bound(PressureTarget, 0f, MostPressure);
            s.PlannedSteam = Bound(PlannedSteam, 0f, MostSteam);
            s.GlassTarget = Bound(GlassTarget, -MostGlass, MostGlass);
            s.Trim = Bound(Trim, 0f, MostTrim);
            s.CoalTarget = Bound(CoalTarget, 0f, MostCoal);
            s.SmokeTrim = Bound(SmokeTrim, 0f, 1f);
            s.RoundLeft = Math.Max(0, Math.Min(MostRound, RoundLeft));
            s.Valve = Bound(Valve, 0f, 1f);
            s.LeastFire = Bound(LeastFire, 0f, 1f);
            s.SafetyValve = Bound(SafetyValve, 0f, MostPressure);
            s.Solids = Bound(Solids, 0f, MostSolids);
            s.StokerThrottle = Bound(StokerThrottle, 0f, 1f);
            s.LeftFrontJet = Bound(LeftFrontJet, 0f, 1f);
            s.RightFrontJet = Bound(RightFrontJet, 0f, 1f);
            s.LeftBackJet = Bound(LeftBackJet, 0f, 1f);
            s.RightBackJet = Bound(RightBackJet, 0f, 1f);
            s.Atomizer = Bound(Atomizer, 0f, 1f);
            s.Heater = Bound(Heater, 0f, 1f);
            s.Notices = Notices & AllNotices;
            return s;
        }

        // False for NaN.
        private static bool Within(float value, float min, float max) => value >= min && value <= max;

        private static bool Share(float value) => Within(value, 0f, 1f);

        private static float Bound(float value, float min, float max) =>
            float.IsNaN(value) ? 0f : value < min ? min : value > max ? max : value;
    }
}
