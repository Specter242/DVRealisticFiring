namespace RealisticFiring.Core.Tests;

 public class FiringRunTests
{
    private const double Dt = 0.02;

    private static FiringRunInputs Working(float speed = 10f) => new FiringRunInputs
    {
        FireOn = true, Speed = speed, Fuel = 0.01f, WaterRate = 3f, ValveSteam = 0f, Smoke = 0.2f, WaterLevel = 0.8f,
    };

    private static void Go(FiringRun run, double seconds, FiringRunInputs inputs)
    {
        for (var i = 0; i < Math.Round(seconds / Dt); i++)
            run.Step(Dt, inputs);
    }

    [Fact]
    public void ARunStartsAsTheEngineMovesWithAFireLit()
    {
        var run = new FiringRun();
        Go(run, 60, Working(0f));
        var cold = Working();
        cold.FireOn = false;
        Go(run, 60, cold);
        Assert.False(run.Report.Any);
        Go(run, 100, Working(-10f));
        Assert.True(run.Report.Any && run.Report.Running);
        Assert.Equal(1000.0, run.Report.Distance, 3);
        Assert.Equal(100.0, run.Report.Seconds, 3);
        Assert.Equal(50.0, run.Report.Fuel, 3);
        Assert.Equal(300.0, run.Report.Water, 3);
    }

    [Fact]
    public void AStationStopGoesOnAndALongStandEndsIt()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        Go(run, FiringRun.StandingEnds - 1, Working(0f));
        Assert.True(run.Report.Running);
        Go(run, 100, Working());
        Assert.Equal(2000.0, run.Report.Distance, 3);
        Go(run, FiringRun.StandingEnds + 1, Working(0f));
        Assert.True(run.Report.Any);
        Assert.False(run.Report.Running);
        var ended = run.Report;
        Go(run, 600, Working(0f));
        Assert.Equal(ended, run.Report);
    }

    [Fact]
    public void ALongTimeSkipEndsItAndAShortOneCountsAsStanding()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var before = run.Report;
        run.StandThroughSkip(FiringRun.StandingEnds - 60);
        Assert.Equal(before, run.Report);
        Go(run, 50, Working(0f));
        Assert.True(run.Report.Running);
        Go(run, 11, Working(0f));
        Assert.False(run.Report.Running);

        // Begun and slept beside before 50 m: over, and the last one kept.
        var last = run.Report;
        Go(run, 20, Working(2f));
        run.StandThroughSkip(8 * 3600);
        Assert.Equal(last, run.Report);
        Assert.False(run.Wait.Next.Any);
        Go(run, 100, Working());
        run.StandThroughSkip(8 * 3600);
        Assert.False(run.Report.Running);
        Assert.Equal(1000.0, run.Report.Distance, 3);
        Assert.Equal(100.0, run.Report.Seconds, 3);

        // The fire's time out goes on through it, and is not run up by a skip with the fire in.
        var cold = Working(0f);
        cold.FireOn = false;
        Go(run, 100, Working());
        run.StandThroughSkip(FiringRun.FireOutEnds + 10, 0);
        Assert.True(run.Report.Running);
        Go(run, FiringRun.FireOutEnds - 10, cold);
        Assert.True(run.Report.Running);
        run.StandThroughSkip(30, 30);
        Assert.False(run.Report.Running);

        // Lit again in between, it starts over, however briefly it burned.
        Go(run, 100, Working());
        Go(run, FiringRun.FireOutEnds - 10, cold);
        run.StandThroughSkip(15, 0);
        run.StandThroughSkip(15, 15);
        Assert.True(run.Report.Running);
        Assert.Equal(15.0, run.Wait.FireOut, 3);
        run.StandThroughSkip(15, 4);
        Assert.Equal(4.0, run.Wait.FireOut, 3);

        // With no run it begins none, nor counts against the next.
        var idle = new FiringRun();
        idle.StandThroughSkip(8 * 3600);
        idle.StandThroughSkip(double.NaN);
        Go(idle, 100, Working());
        Assert.True(idle.Report.Running);
    }

    [Fact]
    public void AFireOutEndsItAndOneRelitSoonDoesNot()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var dead = Working();
        dead.FireOn = false;
        Go(run, FiringRun.FireOutEnds - 1, dead);
        Go(run, 1, Working());
        Assert.True(run.Report.Running);
        Go(run, FiringRun.FireOutEnds + 1, dead);
        Assert.False(run.Report.Running);
    }

    [Fact]
    public void AReloadGoesOnWithWhatTheRunWaitsOn()
    {
        FiringRun Reloaded(FiringRun from)
        {
            var to = new FiringRun();
            Assert.True(to.Restore(from.Report, from.Wait));
            return to;
        }
        var run = new FiringRun();
        Go(run, 100, Working());
        Go(run, FiringRun.StandingEnds - 60, Working(0f));
        run = Reloaded(run);
        Go(run, 50, Working(0f));
        Assert.True(run.Report.Running);
        Go(run, 11, Working(0f));
        Assert.False(run.Report.Running);
        var last = run.Report;

        // Begun, 40 m on: neither the last run nor the new one's first meters are lost.
        Go(run, 20, Working(2f));
        Assert.Equal(last, run.Report);
        run = Reloaded(run);
        Assert.Equal(last, run.Report);
        Go(run, 10, Working(2f));
        Assert.Equal(60.0, run.Report.Distance, 3);

        // A first run, with nothing before it.
        var first = new FiringRun();
        Go(first, 20, Working(2f));
        Assert.False(first.Report.Any);
        first = Reloaded(first);
        Go(first, 10, Working(2f));
        Assert.Equal(60.0, first.Report.Distance, 3);

        // The glass is read on as it was: one low tick after loading is no low water.
        var smooth = new FiringRun();
        Go(smooth, 100, Working());
        var lowest = smooth.Report.LowestLevel;
        smooth = Reloaded(smooth);
        var thrown = Working();
        thrown.WaterLevel = 0f;
        smooth.Step(0.02, thrown);
        Assert.InRange(smooth.Report.LowestLevel, lowest * 0.98f, lowest);

        // One that does not read is left out, and the run kept.
        var damaged = new FiringRun();
        Assert.True(damaged.Restore(last, new FiringRunWait { Stood = double.NaN, Next = last }));
        Assert.Equal(last, damaged.Report);
        Assert.False(damaged.Wait.Next.Any);
    }

    [Fact]
    public void ANudgeInTheYardKeepsTheLastRun()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        Go(run, FiringRun.StandingEnds + 1, Working(0f));
        var last = run.Report;
        Go(run, 20, Working(2f));
        Go(run, FiringRun.StandingEnds + 1, Working(0f));
        Assert.Equal(last, run.Report);
        Go(run, 30, Working(2f));
        Assert.True(run.Report.Running);
        // The new run counts from its first move, not from where it took the last one's place.
        Assert.Equal(60.0, run.Report.Distance, 3);
    }

    [Fact]
    public void ALongRunStillTakesUpATicksFewGrams()
    {
        var run = new FiringRun();
        Assert.True(run.Restore(new FiringRunState { Any = true, Running = true, Distance = 1e6, Seconds = 1e5, Fuel = 2e5, Water = 1e6 }));
        var inputs = Working();
        inputs.Fuel = 0.0001f;
        inputs.WaterRate = 0.05f;
        Go(run, 200, inputs);
        Assert.Equal(2e5 + 1.0, run.Report.Fuel, 3);
        Assert.Equal(1e6 + 10.0, run.Report.Water, 3);
    }

    [Fact]
    public void SmokeValvesAndTheGlassAreReadOnlyWhenTheyCount()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var bad = Working();
        bad.Smoke = SmokeNuisance.HeavySoot;
        bad.ValveSteam = 2f;
        bad.WaterLevel = 0.5f;
        Go(run, 30, bad);
        Go(run, 100, Working());
        Assert.Equal(30.0, run.Report.SmokeSeconds, 3);
        Assert.Equal(60.0, run.Report.ValveSteam, 3);
        Assert.InRange(run.Report.LowestLevel, 0.499f, 0.501f);
    }

    [Fact]
    public void AnAskewTickIsNotTheLowestWater()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var askew = Working();
        askew.WaterLevel = 0f;
        run.Step(Dt, askew);
        Go(run, 10, Working());
        Assert.InRange(run.Report.LowestLevel, 0.79f, 0.8f);
    }

    [Fact]
    public void NoNumberSkipOrTeleportAddsAnything()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var before = run.Report;
        run.Step(double.NaN, Working());
        run.Step(-1.0, Working());
        run.Step(3600.0, Working());
        Assert.Equal(before, run.Report);
        run.Step(Dt, new FiringRunInputs
        {
            FireOn = true, Speed = 5000f, Fuel = float.NaN, WaterRate = float.PositiveInfinity, ValveSteam = -5f, Smoke = float.NaN, WaterLevel = float.NaN,
        });
        var after = run.Report;
        Assert.True(after.Valid);
        Assert.Equal(before.Distance, after.Distance);
        Assert.Equal(before.Fuel, after.Fuel);
        Assert.Equal(before.Water, after.Water);
        Assert.Equal(before.ValveSteam, after.ValveSteam);
        Assert.Equal(before.LowestLevel, after.LowestLevel);
    }

    [Fact]
    public void ASavedRunGoesOnAndADamagedOneIsNone()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        var loaded = new FiringRun();
        Assert.True(loaded.Restore(run.Report));
        Assert.Equal(run.Report, loaded.Report);
        Go(loaded, 100, Working());
        Assert.Equal(2000.0, loaded.Report.Distance, 3);

        var damaged = run.Report;
        damaged.Water = double.NaN;
        Assert.False(loaded.Restore(damaged));
        Assert.False(loaded.Report.Any);
        damaged = run.Report;
        damaged.Fuel = -1.0;
        Assert.False(loaded.Restore(damaged));
    }

    [Fact]
    public void AStepAllocatesNothing()
    {
        var run = new FiringRun();
        Go(run, 100, Working());
        Assert.Equal(0, FireTestKit.Allocated(() => Go(run, 10, Working())));
    }
}
