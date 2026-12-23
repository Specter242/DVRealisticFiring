using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class FiremanEvenFireTests
{
    private readonly ITestOutputHelper output;

    public FiremanEvenFireTests(ITestOutputHelper output) => this.output = output;

    private static FiremanReadings Working(float pressure = 20.5f, float work = 0.6f) => new FiremanReadings
    {
        Pressure = pressure, SafetyValve = 21.7f, Glass = .55f, GlassMass = 4000f, Work = work, FullWorkSteam = 10f,
        Throttle = .6f, Cutoff = .3f, HasStoker = true, StokerFullFeed = FootplateEngine.Fef3Stoker, StokerRunningForward = true,
        TenderWater = 20000f, TenderCoal = 10000f, ShovelMass = 3f, InjectorLeast = .3f, InjectorFullFeed = 10f,
        InjectorStartPressure = 3.5f, Solids = 500f,
    };

    // An even bed of `coal` with `extra` kg more on each listed zone.
    private static FireModel Bed(float coal, params (GrateZone Zone, float Extra)[] extra)
    {
        var fire = FireTestKit.BurningFire(FootplateEngine.Fef3.Firebox, coal, FireTestKit.CleanCoal);
        foreach (var (zone, mass) in extra)
            fire.AddCoal(mass, zone);
        FireTestKit.Run(fire, FireTestKit.Inputs(10f), 60f);
        return fire;
    }

    private static FiremanActions Settle(AutoFireman man, FireModel fire, FiremanReadings r, float seconds)
    {
        FiremanActions a = default;
        for (var t = 0f; t < seconds; t += 0.1f)
            a = man.Step(0.1f, fire, r);
        return a;
    }

    [Fact]
    public void EachSidesFrontLaneIsThrownToTheRowOfThatSideRunningShort()
    {
        // The left side short at the front, the right short at the back: the
        // middle row's sides piled, as the working setting left them.
        var fire = Bed(60f, (GrateZone.MidLeft, 20f), (GrateZone.MidRight, 20f), (GrateZone.BackLeft, 15f), (GrateZone.FrontRight, 15f));
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var a = Settle(man, fire, Working(), 30f);
        output.WriteLine($"left front {a.LeftFrontJet:F2}, right front {a.RightFrontJet:F2}; left back {a.LeftBackJet:F2}, right back {a.RightBackJet:F2}");
        Assert.True(man.Stoking);
        // Farther for the left's front row, shorter for the right's back.
        Assert.True(a.LeftFrontJet > a.RightFrontJet + 0.2f, $"left {a.LeftFrontJet:F2}, right {a.RightFrontJet:F2}");
        // The left back corner piled: its back jet eased to drop part of its lane under the door.
        Assert.True(a.LeftBackJet < a.RightBackJet, $"left back {a.LeftBackJet:F2}, right back {a.RightBackJet:F2}");
    }

    [Fact]
    public void ABackJetNeverThrowsItsCornerCoalOnToTheSidesMiddleRow()
    {
        // Both back corners far short: before tracker #99 the back jets opened
        // wide (1.0), overshooting half their lanes on to the middle row's sides.
        var fire = Bed(40f, (GrateZone.MidLeft, 20f), (GrateZone.MidRight, 20f), (GrateZone.FrontLeft, 20f), (GrateZone.FrontRight, 20f));
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var a = Settle(man, fire, Working(), 20f);
        var stoker = new Stoker(new StokerSpec(fire.Parameters, FootplateEngine.Fef3Stoker) { MeanCoalBetweenJams = 0f }, fire.Parameters);
        // At about the draft 60 % work makes on the FEF-3's bench, against the
        // same setting with the back jets shut (their lanes then under the door).
        var air = 0.9f * fire.Parameters.MaxCombustionRate * FireModel.AirPerCoal;
        float[] lumps = new float[GrateLayout.ZoneCount], fines = new float[GrateLayout.ZoneCount];
        float[] shut = new float[GrateLayout.ZoneCount], shutFines = new float[GrateLayout.ZoneCount];
        stoker.Distribute(a.StokerSettings, 20.5f, air, lumps, fines);
        var noBack = a.StokerSettings;
        noBack.LeftBack = noBack.RightBack = 0f;
        stoker.Distribute(noBack, 20.5f, air, shut, shutFines);
        output.WriteLine($"back jets {a.LeftBackJet:F2}/{a.RightBackJet:F2}: back corners {lumps[(int)GrateZone.BackLeft]:P1}, {lumps[(int)GrateZone.BackRight]:P1} of the lumps; " +
                         $"middle row's sides {lumps[(int)GrateZone.MidLeft]:P1}, {lumps[(int)GrateZone.MidRight]:P1} ({shut[(int)GrateZone.MidLeft]:P1}, {shut[(int)GrateZone.MidRight]:P1} with them shut)");
        Assert.Equal(shut[(int)GrateZone.MidLeft], lumps[(int)GrateZone.MidLeft], 4);
        Assert.Equal(shut[(int)GrateZone.MidRight], lumps[(int)GrateZone.MidRight], 4);
        // Each corner gets most of its lane.
        var lane = new StokerSpec(fire.Parameters, 1f).BackLaneShare * (1f - new StokerSpec(fire.Parameters, 1f).FinesShare);
        Assert.True(lumps[(int)GrateZone.BackLeft] > 0.9f * lane, $"left corner {lumps[(int)GrateZone.BackLeft]:P1} of the lumps, its lane {lane:P1}");
        Assert.True(lumps[(int)GrateZone.BackRight] > 0.9f * lane);
    }

    [Fact]
    public void APileIsRakedLevelThroughTheDoorAndNotAgainAtOnce()
    {
        var fire = Bed(45f, (GrateZone.MidRight, 25f));
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var r = Working();
        GrateZone? raked = null;
        var door = 0f;
        var rakes = 0;
        for (var t = 0f; t < AutoFireman.RakeGap - 5f; t += 0.1f)
        {
            var a = man.Step(0.1f, fire, r);
            if (a.Rake.HasValue)
            {
                raked = a.Rake;
                door = a.Door;
                rakes++;
                var before = fire.Zones[(int)GrateZone.MidRight].Coal;
                fire.Rake(a.Rake.Value);
                output.WriteLine($"raked {a.Rake} at {t:F1} s: {before:F1} -> {fire.Zones[(int)GrateZone.MidRight].Coal:F1} kg");
            }
        }
        Assert.Equal(GrateZone.MidRight, raked);
        Assert.Equal(1f, door);
        Assert.Equal(1, rakes);
    }

    [Fact]
    public void AnEvenBedIsNotRaked()
    {
        var fire = Bed(150f);
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var r = Working();
        for (var t = 0f; t < 300f; t += 0.1f)
            Assert.Null(man.Step(0.1f, fire, r).Rake);
    }

    [Fact]
    public void BesideTheStokerHeFiresTheZonesItStarvesButNotABedOverHisMark()
    {
        // The middle column, which the lanes' 72 % to their own sides misses, short.
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var r = Working();
        var fire = Bed(30f, (GrateZone.BackLeft, 20f), (GrateZone.MidLeft, 20f), (GrateZone.FrontLeft, 20f),
            (GrateZone.BackRight, 20f), (GrateZone.MidRight, 20f), (GrateZone.FrontRight, 20f));
        var aims = new List<GrateZone>();
        var most = 0;
        var round = 0;
        for (var t = 0f; t < 60f; t += 0.1f)
        {
            var a = man.Step(0.1f, fire, r);
            if (a.Shovelful > 0f)
            {
                aims.Add(a.Aim);
                round = man.RoundLeft > 0 ? round + 1 : 0;
                fire.AddCoal(a.Shovelful, a.Aim);
            }
            most = Math.Max(most, man.RoundLeft);
        }
        output.WriteLine($"bed {fire.CoalMass:F0}/{man.CoalTarget:F0}; throws at {string.Join(", ", aims)}");
        Assert.NotEmpty(aims);
        // The thin middle column first, and never the sides' piled middle and front rows.
        Assert.True(aims.Count(z => GrateLayout.Column(z) == 1) >= 2 * aims.Count / 3, string.Join(", ", aims));
        Assert.DoesNotContain(aims, z => GrateLayout.Column(z) != 1 && GrateLayout.Row(z) > 0);
        Assert.True(most <= AutoFireman.StokerRound);

        // Well over his mark, nothing by hand, however a zone runs.
        // Lighter work: his mark falls well under the bed.
        r = Working(work: 0.35f);
        var heavy = FireTestKit.BurningFire(FootplateEngine.Fef3.Firebox, 150f, FireTestKit.CleanCoal);
        heavy.AddCoal(30f, GrateZone.MidLeft);
        var thrown = 0;
        var least = float.MaxValue;
        for (var t = 0f; t < 60f; t += 0.1f)
        {
            if (man.Step(0.1f, heavy, r).Shovelful > 0f) thrown++;
            least = Math.Min(least, heavy.CoalMass / man.CoalTarget);
        }
        output.WriteLine($"heavy bed at least {least:P0} of his mark; {thrown} throws");
        Assert.True(least > 1f + 0.5f * 0.15f);
        Assert.Equal(0, thrown);
    }

    [Fact]
    public void TheFef3AfterHeavyWorkAheadKeepsAnEvenBedWithLessDoorWork()
    {
        // 1010011's FEF-3 (tracker #99): after "heavy work ahead", 14-15 kg on
        // one side, 30+ on the other, 3-5 elsewhere. On origin/main's bench:
        // the thickest zone 1.74 times its share on average, 2.21 at most, 5.7
        // door moves a minute.
        var engine = FootplateEngine.Fef3;
        var fp = new Footplate(coal: 60f, pressure: AutoFireman.PressureFor(FiremanMode.Road, engine.SafetyValve), injectorDelivery: 10.5f,
            stokerFeed: FootplateEngine.Fef3Stoker, engine: engine);
        fp.Stoker!.Spec.BackLaneShare *= 0.7f;
        fp.EngineSteam = 0.3f * fp.FullWork;
        fp.Run(300f);
        fp.Fireman.Call = FiremanCall.HeavyAhead;
        var sum = 0f;
        var most = 0f;
        var samples = 0;
        var doorMoves = 0;
        var lastDoor = fp.Door;
        fp.Run(720f, e =>
        {
            if (Math.Abs(e.Door - lastDoor) > 0.05f) doorMoves++;
            lastDoor = e.Door;
            if ((int)(e.Time / Footplate.Dt) % 20 != 0) return;
            var over = Thickest(e.Fire);
            sum += over;
            most = Math.Max(most, over);
            samples++;
        });
        output.WriteLine($"thickest zone {sum / samples:F2}x its share on average, {most:F2}x at most; {doorMoves / 12f:F1} door moves a minute; pressure {fp.Pressure:F2}");
        Assert.True(sum / samples < 1.4f, $"thickest {sum / samples:F2}x on average");
        Assert.True(most < 1.8f, $"thickest {most:F2}x at most");
        Assert.True(doorMoves / 12f < 4f, $"{doorMoves / 12f:F1} door moves a minute");
        Assert.True(fp.Pressure > fp.Fireman.PressureTarget - 0.5f);
    }

    private static Footplate Fef(float coalShare, FireTuning? tuning = null, float draft = 1f)
    {
        var engine = FootplateEngine.Fef3;
        var fp = new Footplate(coal: coalShare * engine.Firebox.MaxCoalCapacity, pressure: AutoFireman.PressureFor(FiremanMode.Road, engine.SafetyValve),
            injectorDelivery: 10.5f, stokerFeed: FootplateEngine.Fef3Stoker, pumpFeed: 9.46f, engine: engine, tuning: tuning) { DraftScale = draft };
        fp.Stoker!.Spec.BackLaneShare *= 0.7f;
        return fp;
    }

    [Fact]
    public void ASmokyFireAtHisMarkIsLetPileAndCarriedLighter()
    {
        // Smoky coal on half the draft at 70 % work, from a stop: 1.27.3's piled
        // bed never went black; the even bed of the first build was black 169 s
        // in ten minutes, its bed short of air with no thin spots to pass any.
        var fp = Fef(0.2f, new FireTuning { ClinkerTendency = 0f, SootGain = 16f }, 0.5f);
        fp.Standing = true;
        fp.Run(300f);
        fp.Standing = false;
        fp.EngineSteam = 0.7f * fp.FullWork;
        float black = 0f, trim = 0f;
        var limited = false;
        fp.Run(600f, e =>
        {
            if (e.Fire.SootDensity > AutoFireman.BlackSmoke) black += Footplate.Dt;
            limited |= e.Fireman.SmokeLimited;
            trim = Math.Max(trim, e.Fireman.SmokeTrim);
        });
        output.WriteLine($"black {black:F0} s; lanes let go {limited}; mark lightened by up to {trim:P0}; pressure {fp.Pressure:F2}");
        Assert.True(limited);
        Assert.True(trim > 0.1f);
        Assert.True(black < 40f, $"black {black:F0} s");
        Assert.True(fp.Pressure > fp.Fireman.PressureTarget - 1f);

        // On the clean bench the stack never sends him there.
        var clean = Fef(0.3f);
        clean.EngineSteam = 0.6f * clean.FullWork;
        var ever = false;
        clean.Run(900f, e => ever |= e.Fireman.SmokeLimited || e.Fireman.SmokeTrim > 0f);
        Assert.False(ever);
    }

    [Fact]
    public void DriftingWithThePullsHeavyFireSmokingHeOpensTheDraftShortOfTheSafetyValve()
    {
        // Smoky coal on 60 % of the draft, a hard pull, then three minutes
        // rolling with the throttle shut: 1.27.3 black 88 s, the first build 132.
        var fp = Fef(0.3f, new FireTuning { ClinkerTendency = 0f, SootGain = 10f }, 0.6f);
        fp.EngineSteam = 0.3f * fp.FullWork;
        fp.Run(300f);
        fp.EngineSteam = 0.7f * fp.FullWork;
        fp.Run(480f);
        fp.Throttle = 0f;
        fp.EngineSteam = 0f;
        float black = 0f, blower = 0f;
        var opened = false;
        var blown = fp.BlownOff;
        fp.Run(180f, e =>
        {
            if (e.Fire.SootDensity > AutoFireman.BlackSmoke) black += Footplate.Dt;
            if (e.Fireman.DriftDraft)
            {
                opened = true;
                blower = Math.Max(blower, e.Blower);
                Assert.True(e.Pressure < e.SafetyValve, "the drift's draft at the safety valve");
            }
        });
        output.WriteLine($"black {black:F0} s; draft opened {opened}, blower {blower:F2}; blown off {fp.BlownOff - blown:F1} kg");
        Assert.True(opened);
        Assert.Equal(1f, blower);
        Assert.True(black < 88f, $"black {black:F0} s");
        Assert.True(fp.BlownOff - blown < 2f);

        // Steam on again, it is no drift.
        fp.Throttle = null;
        fp.EngineSteam = 0.5f * fp.FullWork;
        fp.Run(5f);
        Assert.False(fp.Fireman.DriftDraft);
    }

    private static float Thickest(FireModel fire)
    {
        var weights = 0f;
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
            weights += fire.DraftWeight((GrateZone)i) * fire.DraftWeight((GrateZone)i);
        var most = 0f;
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
        {
            var w = fire.DraftWeight((GrateZone)i);
            most = Math.Max(most, fire.Zones[i].Coal / Math.Max(0.1f, fire.CoalMass * w * w / weights));
        }
        return most;
    }
}
