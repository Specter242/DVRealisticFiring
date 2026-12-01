using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class FiremanEvenFireReport
{
    private readonly ITestOutputHelper output;

    public FiremanEvenFireReport(ITestOutputHelper output) => this.output = output;

    private static (FootplateEngine Engine, float Stoker, float Injector, float Pump) Engine(string name) => name switch
    {
        "FEF-3" => (FootplateEngine.Fef3, FootplateEngine.Fef3Stoker, 10.5f, 9.46f),
        "S484-840" => (FootplateEngine.S484840, FootplateEngine.S484840Stoker, 10.5f, 9.46f),
        "Hudson" => (FootplateEngine.Hudson, FootplateEngine.HudsonStoker, 10.5f, 8.4f),
        "QJ" => (FootplateEngine.Qj, FootplateEngine.QjStoker, 8f, 0f),
        "S282 stoker" => (FootplateEngine.S282Like, 1.56f, 4f, 6.94f),
        "S282" => (FootplateEngine.S282Like, 0f, 4f, 0f),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static Footplate Make(string name, float coalShare, bool pump = false, FireTuning? tuning = null)
    {
        var (engine, stoker, injector, pumpFeed) = Engine(name);
        var fp = new Footplate(coal: coalShare * engine.Firebox.MaxCoalCapacity,
            pressure: AutoFireman.PressureFor(FiremanMode.Road, engine.SafetyValve), injectorDelivery: injector,
            stokerFeed: stoker, pumpFeed: pump ? pumpFeed : 0f, engine: engine, tuning: tuning);
        // The FEF-3's BK stoker starves the back corners (LocomotiveProfiles: StokerBackLanes 0.7).
        if (name == "FEF-3")
            fp.Stoker!.Spec.BackLaneShare *= 0.7f;
        return fp;
    }

    /// <summary>What a stretch of running showed.</summary>
    private sealed class Watch
    {
        public float PressureHigh;
        public float Seconds, Low = float.MaxValue, PressureSum, MostOver, LeastUnder = float.MaxValue, SpreadSum, ThinSum, Black, Waiting, StokerStoppedShort;
        public int Throws, DoorMoves, Rakes, Samples, FeedChanges, DamperMoves;
        private float lastDamper = float.NaN;
        public float PumpSeconds, Racing, GlassLow = float.MaxValue, GlassHigh, PumpValveMost, PumpWater;
        public int JetMoves;
        private float lastJet = float.NaN;
        // The smoke fee as if all of it were in a town (SmokeNuisance: heavy soot past its grace, $100 a minute).
        public float Heavy;
        public double Fee;
        private readonly SmokeNuisance town = new SmokeNuisance();
        private float lastDoor = float.NaN;
        private bool? lastPump;

        public void Tick(Footplate e)
        {
            Seconds += Footplate.Dt;
            Low = Math.Min(Low, e.Pressure);
            PressureHigh = Math.Max(PressureHigh, e.Pressure);
            PressureSum += e.Pressure * Footplate.Dt;
            if (!float.IsNaN(lastDoor) && Math.Abs(e.Door - lastDoor) > 0.05f) DoorMoves++;
            lastDoor = e.Door;
            if (e.Last.Shovelful > 0f) Throws++;
            if (!float.IsNaN(lastDamper) && Math.Abs(e.Damper - lastDamper) > 0.05f) DamperMoves++;
            lastDamper = e.Damper;
            if (e.Last.Rake.HasValue) Rakes++;
            if (e.Fire.SootDensity > AutoFireman.BlackSmoke) Black += Footplate.Dt;
            var smoke = SmokeNuisance.CoalSmoke(e.Fire);
            if (smoke >= SmokeNuisance.HeavySoot) Heavy += Footplate.Dt;
            Fee += town.Step(Footplate.Dt, SmokeDistrict.HarborTown, smoke, e.Fire.FireOn, false).Fee;
            if (e.Fireman.WaitingOnSmoke) Waiting += Footplate.Dt;
            if (e.Stoker != null && e.EngineSteam > 0.05f && !e.Fireman.Stoking && e.Fire.CoalMass < e.Fireman.CoalTarget)
                StokerStoppedShort += Footplate.Dt;
            if (e.Fireman.OnPump) PumpSeconds += Footplate.Dt;
            PumpValveMost = Math.Max(PumpValveMost, e.PumpValve);
            PumpWater += e.PumpFlow.WaterIn * Footplate.Dt;
            if (!float.IsNaN(lastJet) && Math.Abs(e.StokerControls.LeftFront - lastJet) > 0.1f) JetMoves++;
            if (float.IsNaN(lastJet) || Math.Abs(e.StokerControls.LeftFront - lastJet) > 0.1f) lastJet = e.StokerControls.LeftFront;
            if (e.PumpFlow.State == FeedPumpState.Racing) Racing += Footplate.Dt;
            if (lastPump.HasValue && lastPump.Value != e.Fireman.OnPump) FeedChanges++;
            lastPump = e.Fireman.OnPump;
            GlassLow = Math.Min(GlassLow, e.Glass);
            GlassHigh = Math.Max(GlassHigh, e.Glass);
            // The bed's spread, each second: its thickest and thinnest zones over their shares of the coal there.
            if ((int)(Seconds / Footplate.Dt) % 20 == 0)
            {
                var (over, under) = Spread(e.Fire);
                MostOver = Math.Max(MostOver, over);
                LeastUnder = Math.Min(LeastUnder, under);
                SpreadSum += over;
                ThinSum += under;
                Samples++;
            }
        }

        public float Mean => PressureSum / Math.Max(1e-3f, Seconds);
        public float MeanOver => SpreadSum / Math.Max(1, Samples);
        public float MeanUnder => ThinSum / Math.Max(1, Samples);
        public float PerMinute(int n) => n * 60f / Math.Max(1e-3f, Seconds);
    }

    // The thickest and thinnest zones as multiples of their shares of the bed,
    // shares going with the square of each zone's draft as the fireman weighs them.
    private static (float Over, float Under) Spread(FireModel fire)
    {
        var weights = 0f;
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
            weights += fire.DraftWeight((GrateZone)i) * fire.DraftWeight((GrateZone)i);
        float over = 0f, under = float.MaxValue;
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
        {
            var w = fire.DraftWeight((GrateZone)i);
            var share = Math.Max(0.1f, fire.CoalMass * w * w / weights);
            over = Math.Max(over, fire.Zones[i].Coal / share);
            under = Math.Min(under, fire.Zones[i].Coal / share);
        }
        return (over, under);
    }

    private static string Zones(FireModel f) =>
        string.Join(" | ", Enumerable.Range(0, GrateLayout.Rows).Reverse().Select(row =>
            string.Join(" ", Enumerable.Range(0, GrateLayout.Columns).Select(c => f.Zones[(int)GrateLayout.At(row, c)].Coal.ToString("F1").PadLeft(5)))));

    [Theory]
    [InlineData(0.3f, false)]
    [InlineData(0.6f, false)]
    [InlineData(0.3f, true)]
    public void Fef3AfterHeavyWorkAhead(float work, bool fixedJets)
    {
        var fp = Make("FEF-3", 0.3f);
        // A stoker whose jets the fireman cannot reach stays at the working setting.
        fp.FixedJets = fixedJets;
        fp.EngineSteam = 0.3f * fp.FullWork;
        fp.Run(300f);
        fp.Fireman.Call = FiremanCall.HeavyAhead;
        fp.EngineSteam = work * fp.FullWork;
        var watch = new Watch();
        fp.Run(720f, watch.Tick);
        output.WriteLine($"FEF-3{(fixedJets ? " (jets fixed)" : "")} Heavy call then {work:P0} for 12 min: pressure low {watch.Low:F2} mean {watch.Mean:F2} end {fp.Pressure:F2} " +
                         $"(mark {fp.Fireman.PressureTarget:F2}); thickest zone {watch.MeanOver:F2}x its share on average, {watch.MostOver:F2}x at most, " +
                         $"thinnest {watch.MeanUnder:F2}x on average, {watch.LeastUnder:F2}x at least; {watch.PerMinute(watch.Throws):F1} throws, {watch.PerMinute(watch.DoorMoves):F1} door moves, " +
                         $"{watch.PerMinute(watch.Rakes):F2} rakes a minute; bed {fp.Fire.CoalMass:F0}/{fp.Fireman.CoalTarget:F0} kg, front to back [{Zones(fp.Fire)}]");
    }

    [Theory]
    [InlineData("FEF-3", 0.6f)]
    [InlineData("FEF-3", 0.75f)]
    [InlineData("S282 stoker", 0.7f)]
    [InlineData("S282 stoker", 0.85f)]
    [InlineData("Hudson", 0.6f)]
    [InlineData("S484-840", 0.6f)]
    [InlineData("QJ", 0.6f)]
    [InlineData("S282", 0.7f)]
    public void HardPull(string name, float work)
    {
        var fp = Make(name, 0.3f, pump: true);
        fp.EngineSteam = 0.3f * fp.FullWork;
        fp.Run(300f);
        fp.EngineSteam = work * fp.FullWork;
        var watch = new Watch();
        fp.Run(900f, watch.Tick);
        output.WriteLine($"{name} 30 % then {work:P0} for 15 min: pressure low {watch.Low:F2} mean {watch.Mean:F2} end {fp.Pressure:F2} " +
                         $"(mark {fp.Fireman.PressureTarget:F2}); thickest zone {watch.MeanOver:F2}x its share on average, {watch.MostOver:F2}x at most, " +
                         $"thinnest {watch.MeanUnder:F2}x on average, {watch.LeastUnder:F2}x at least; {watch.PerMinute(watch.Throws):F1} throws, {watch.PerMinute(watch.DoorMoves):F1} door moves, " +
                         $"{watch.PerMinute(watch.Rakes):F2} rakes, {watch.PerMinute(watch.JetMoves):F1} left front jet moves a minute; black {watch.Black:F0} s, fee ${watch.Fee:F0}; on the pump {watch.PumpSeconds:F0} s; " +
                         $"bed {fp.Fire.CoalMass:F0}/{fp.Fireman.CoalTarget:F0} kg, front to back [{Zones(fp.Fire)}]");
    }

    [Theory]
    [InlineData("FEF-3")]
    [InlineData("S282 stoker")]
    [InlineData("Hudson")]
    public void PumpThroughARun(string name)
    {
        var fp = Make(name, 0.2f, pump: true);
        fp.Standing = true;
        fp.Run(120f);
        var phases = new List<string>();
        void Phase(string label, float seconds, Action set)
        {
            set();
            var watch = new Watch();
            var firstPump = -1f;
            fp.Run(seconds, e =>
            {
                watch.Tick(e);
                if (firstPump < 0f && e.Fireman.OnPump) firstPump = watch.Seconds;
            });
            phases.Add($"{label}: on the pump {watch.PumpSeconds:F0} of {seconds:F0} s" + (firstPump >= 0f ? $" (from {firstPump:F0} s)" : "") +
                       $", {watch.FeedChanges} feed changes, the pump's valve at most {watch.PumpValveMost:F2}, {watch.PumpWater:F0} kg pumped, racing {watch.Racing:F0} s, glass {watch.GlassLow:P0}-{watch.GlassHigh:P0}, pressure low {watch.Low:F2}");
        }
        Phase("starting, 50 %", 300f, () => { fp.Standing = false; fp.Throttle = null; fp.EngineSteam = 0.5f * fp.FullWork; });
        Phase("drifting", 90f, () => { fp.Throttle = 0f; fp.EngineSteam = 0f; });
        Phase("working, 50 %", 180f, () => { fp.Throttle = null; fp.EngineSteam = 0.5f * fp.FullWork; });
        Phase("drifting", 40f, () => { fp.Throttle = 0f; fp.EngineSteam = 0f; });
        Phase("standing", 60f, () => { fp.Standing = true; });
        output.WriteLine($"{name} pump: " + string.Join("; ", phases));
    }

    public static IEnumerable<object[]> SmokyCases()
    {
        foreach (var name in new[] { "FEF-3", "S282 stoker", "Hudson", "S484-840", "QJ" })
            foreach (var (draft, gain) in new[] { (0.6f, 10f), (0.5f, 16f) })
                foreach (var work in new[] { 0.4f, 0.5f, 0.7f })
                    yield return new object[] { name, work, draft, gain };
    }

    [Theory]
    [MemberData(nameof(SmokyCases))]
    public void SmokyCoalOnAPoorDraft(string name, float work, float draft, float sootGain)
    {
        // A coal that smokes more than the bench's clean coal, on a draft short of
        // the fit's: black spells the clean bench never shows.
        var fp = Make(name, 0.2f, pump: true, tuning: new FireTuning { ClinkerTendency = 0f, SootGain = sootGain });
        fp.DraftScale = draft;
        fp.Standing = true;
        fp.Run(300f);
        fp.Standing = false;
        fp.EngineSteam = work * fp.FullWork;
        var watch = new Watch();
        fp.Run(600f, watch.Tick);
        output.WriteLine($"SMOKY|{name}|gain {sootGain:F0} draft {draft:P0} work {work:P0}|black {watch.Black:F0} s|heavy {watch.Heavy:F0} s|fee ${watch.Fee:F0}|" +
                         $"stopped under mark {watch.StokerStoppedShort:F0} s|p low {watch.Low:F2} mean {watch.Mean:F2} mark {fp.Fireman.PressureTarget:F2}|" +
                         $"thickest {watch.MeanOver:F2}x ({watch.MostOver:F2})|bed {fp.Fire.CoalMass:F0}/{fp.Fireman.CoalTarget:F0}|blown off {fp.BlownOff:F0} kg");
    }

    public static IEnumerable<object[]> DriftCases()
    {
        foreach (var name in new[] { "FEF-3", "S282 stoker", "Hudson", "S484-840", "QJ", "S282" })
            foreach (var smoky in new[] { false, true })
                yield return new object[] { name, smoky };
    }

    [Theory]
    [MemberData(nameof(DriftCases))]
    public void DriftAfterAHardPull(string name, bool smoky)
    {
        // A hard pull, then the throttle shut rolling for three minutes: the heavy
        // fire still burning, the stoker shut, the pump (where fitted) kept.
        var fp = Make(name, 0.3f, pump: true, tuning: smoky ? new FireTuning { ClinkerTendency = 0f, SootGain = 10f } : null);
        if (smoky) fp.DraftScale = 0.6f;
        fp.EngineSteam = 0.3f * fp.FullWork;
        fp.Run(300f);
        fp.EngineSteam = 0.7f * fp.FullWork;
        var pull = new Watch();
        fp.Run(480f, pull.Tick);
        fp.Throttle = 0f;
        fp.EngineSteam = 0f;
        var drift = new Watch();
        var blown = fp.BlownOff;
        fp.Run(180f, drift.Tick);
        output.WriteLine($"DRIFT|{name}|{(smoky ? "smoky, 60 % draft" : "clean")}|pull: black {pull.Black:F0} s, p low {pull.Low:F2} mean {pull.Mean:F2}, thickest {pull.MeanOver:F2}x|" +
                         $"drift: black {drift.Black:F0} s, heavy {drift.Heavy:F0} s, fee ${pull.Fee + drift.Fee:F0}, p high {drift.PressureHigh:F2} mean {drift.Mean:F2}, blown off {fp.BlownOff - blown:F1} kg, " +
                         $"damper moves {drift.DamperMoves}, on the pump {drift.PumpSeconds:F0} s, bed {fp.Fire.CoalMass:F0} kg, damper {fp.Damper:F2}, blower {fp.Blower:F2}, door {fp.Door:F2}");
    }
}
