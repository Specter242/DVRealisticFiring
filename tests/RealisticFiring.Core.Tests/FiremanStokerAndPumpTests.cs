using RealisticFiring.Core;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class FiremanStokerAndPumpTests
{
    private readonly ITestOutputHelper output;

    public FiremanStokerAndPumpTests(ITestOutputHelper output) => this.output = output;

    private const float Cruise = 2.5f;
    private const float Climb = 4f;

    // The S282's retrofit stoker, at full speed, in firebox kg/s.
    private const float S282Stoker = 1.56f;

    private static (FireModel Fire, AutoFireman Man, FiremanReadings Readings) FeedingStoker(float coal = 30f)
    {
        var fire = FireTestKit.BurningFire(Footplate.S282, coal, FireTestKit.CleanCoal);
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var r = new FiremanReadings {
            Pressure = 14f, SafetyValve = 15f, Glass = .55f, Work = .8f, FullWorkSteam = 6f,
            Throttle = .8f, Cutoff = .25f, HasStoker = true, StokerFullFeed = S282Stoker,
            TenderWater = 20000f, TenderCoal = 10000f, ShovelMass = 3f
        };
        FiremanActions a = default;
        for (var i = 0; i < 1200; i++) a = man.Step(.1f, fire, r);
        Assert.True(a.StokerThrottle > .1f);
        return (fire, man, r);
    }

    [Fact]
    public void ABlackStackOverHisMarkStopsTheStokerAndItResumesWhenTheStackClears()
    {
        var (fire, man, r) = FeedingStoker();
        // Over his mark: a heavy bed smoking black is overfired.
        fire.AddCoal(1.3f * man.CoalTarget - fire.CoalMass, GrateZone.UnderDoor);
        FireTestKit.Run(fire, FireTestKit.Inputs(.2f), 30f);
        Assert.True(fire.SootDensity > AutoFireman.BlackSmoke, $"soot {fire.SootDensity}");
        var a = man.Step(.1f, fire, r);
        Assert.True(fire.CoalMass > man.CoalTarget, $"bed {fire.CoalMass:F0} against his mark {man.CoalTarget:F0}");
        Assert.True(man.WaitingOnSmoke);
        Assert.False(man.EasingOnSmoke);
        Assert.Equal(0f, a.StokerThrottle);
        Assert.Equal(0f, a.Shovelful);
        Assert.False(man.Stoking);
        FireTestKit.Run(fire, FireTestKit.Inputs(25f, .2f), 120f);
        Assert.True(fire.SootDensity < AutoFireman.BlackSmoke);
        for (var i = 0; i < 20; i++) a = man.Step(.1f, fire, r);
        Assert.True(a.StokerThrottle > 0f);
    }

    [Fact]
    public void ABlackStackUnderHisMarkWorkingEasesTheStokerAndOpensTheDraftRatherThanStoppingIt()
    {
        // Tracker #78: stopped for black smoke about half the time with the
        // bed 15 to 25 % under his mark, the pressure fell 4 bar in four minutes.
        var (fire, man, r) = FeedingStoker();
        var feeding = man.Step(.1f, fire, r);
        fire.AddCoal(10f, GrateZone.UnderDoor);
        FireTestKit.Run(fire, FireTestKit.Inputs(.2f), 30f);
        Assert.True(fire.SootDensity > AutoFireman.BlackSmoke, $"soot {fire.SootDensity}");
        // The bed burning as it was when he last watched it.
        for (var i = 0; i < 100; i++) man.Step(.1f, FireTestKit.BurningFire(Footplate.S282, fire.CoalMass, FireTestKit.CleanCoal), r);
        FiremanActions a = default;
        for (var i = 0; i < 40; i++) a = man.Step(.1f, fire, r);
        output.WriteLine($"bed {fire.CoalMass:F0}/{man.CoalTarget:F0}, throttle {a.StokerThrottle:F2} (feeding {feeding.StokerThrottle:F2}), blower {a.Blower:F2}, damper {a.Damper:F2}, door {a.Door:F2}");
        Assert.True(fire.CoalMass < man.CoalTarget);
        Assert.True(man.WaitingOnSmoke);
        Assert.True(man.EasingOnSmoke);
        Assert.True(man.Stoking);
        Assert.True(a.StokerThrottle > 0f, "he stopped the stoker under his mark");
        // No catching up: no more than SmokeFeed of what he saw the bed burn.
        Assert.True(a.StokerThrottle < feeding.StokerThrottle);
        Assert.Equal(0f, a.Shovelful);
        Assert.True(GlobeValve.BevelDisc.Flow(a.Blower) >= AutoFireman.SmokeWorkingBlower - 0.001f);
        Assert.Equal(1f, a.Damper);
        Assert.True(a.Door >= AutoFireman.DoorCrack);

        // At the safety valve it still stops: that is the pressure's stop, not the smoke's.
        r.Pressure = 14.9f;
        a = man.Step(.1f, fire, r);
        Assert.Equal(0f, a.StokerThrottle);
        Assert.False(man.EasingOnSmoke);
    }

    [Theory]
    [InlineData(14.9f)]
    [InlineData(15.1f)]
    public void PressureStopsStokerFeedImmediatelyAsItStopsHandFiring(float pressure)
    {
        var (fire, man, r) = FeedingStoker();
        r.Pressure = pressure;
        var a = man.Step(.1f, fire, r);
        Assert.Equal(0f, a.StokerThrottle);
        Assert.Equal(0f, a.Shovelful);
        Assert.False(man.Stoking);
        r.Pressure = 14f;
        for (var i = 0; i < 300; i++) a = man.Step(.1f, fire, r);
        Assert.True(a.StokerThrottle > 0f);
    }

    [Fact]
    public void APressureStopStillAllowsJamReversalTableClearingAndRescuingAThinBed()
    {
        var (fire, man, r) = FeedingStoker();
        r.Pressure = 14.9f; r.StokerJammed = true;
        var a = man.Step(.1f, fire, r);
        Assert.Equal(StokerDirection.Reverse, a.StokerDirection);
        Assert.True(a.StokerThrottle > 0f);
        r.StokerJammed = false; r.StokerTableLoaded = true;
        a = man.Step(.1f, fire, r);
        Assert.Equal(0f, a.StokerThrottle);
        Assert.True(a.ClearStokerTable && GlobeValve.BevelDisc.Flow(a.MasterJet) > .35f && a.Door == 1f);
        r.StokerTableLoaded = false;
        fire.Restore(true, 5f);
        a = man.Step(.1f, fire, r);
        Assert.True(a.StokerThrottle > 0f);
    }

    [Fact]
    public void AStoppedStokerStillOpensEveryJetToClearItsTable()
    {
        var engine = new Footplate(stokerFeed: S282Stoker);
        engine.Run(30f);
        var readings = engine.Readings; readings.StokerTableLoaded = true;
        var action = engine.Fireman.Step(.1f, engine.Fire, readings);
        Assert.False(engine.Fireman.Stoking);
        Assert.True(action.ClearStokerTable && action.FrontJets > 0f && action.BackJets > 0f && action.FinesJet > 0f);
        Assert.Equal(1f, action.Door);
    }

    [Fact]
    public void SustainedVisibleOverloadPromptsAReverseBeforeAJamButNormalLoadDoesNot()
    {
        var engine = new Footplate(stokerFeed: S282Stoker) { EngineSteam = Cruise };
        engine.Run(60f);
        var readings = engine.Readings;
        readings.StokerThrottle = .7f; readings.StokerEngineSpeed = .4f;
        readings.StokerEnginePressure = 4f; readings.StokerWorkingPressure = 2.5f;
        readings.StokerRunningForward = true;
        FiremanActions action = default;
        for (int i = 0; i < 70; i++) action = engine.Fireman.Step(.1f, engine.Fire, readings);
        Assert.Equal(StokerDirection.Forward, action.StokerDirection);
        for (int i = 0; i < 20; i++) action = engine.Fireman.Step(.1f, engine.Fire, readings);
        Assert.Equal(StokerDirection.Reverse, action.StokerDirection);
        readings.StokerRunningForward = false;
        for (int i = 0; i < 90; i++) action = engine.Fireman.Step(.1f, engine.Fire, readings);
        Assert.Equal(StokerDirection.Forward, action.StokerDirection);
        readings.StokerRunningForward = true; readings.StokerEngineSpeed = .7f; readings.StokerEnginePressure = 1.75f;
        for (int i = 0; i < 700; i++)
            Assert.Equal(StokerDirection.Forward, engine.Fireman.Step(.1f, engine.Fire, readings).StokerDirection);
    }

    [Fact]
    public void CoalSeenOnTheTableMakesHimEaseFeedAndUseTheHook()
    {
        var engine = new Footplate(stokerFeed: S282Stoker) { EngineSteam = Cruise };
        engine.Run(60f);
        var readings = engine.Readings; readings.StokerTableLoaded = true;
        var actions = engine.Fireman.Step(FireTestKit.Dt, engine.Fire, readings);
        Assert.True(actions.ClearStokerTable);
        Assert.Equal(1f, actions.Door);
        Assert.InRange(GlobeValve.PlugThrottling.Flow(actions.StokerThrottle), 0f, .45f);
        Assert.True(GlobeValve.BevelDisc.Flow(actions.MasterJet) > .35f);
        readings.StokerJammed = true;
        actions = engine.Fireman.Step(FireTestKit.Dt, engine.Fire, readings);
        Assert.Equal(StokerDirection.Reverse, actions.StokerDirection);
        Assert.False(actions.ClearStokerTable);
    }

    [Fact]
    public void WithAStokerHeRunsItAndHandFiresOnlyWhatItStarves()
    {
        var engine = new Footplate(stokerFeed: S282Stoker);
        engine.EngineSteam = Cruise;
        engine.Run(300f);
        var stokedBefore = engine.Stoked;
        var firedBefore = engine.CoalFired;
        var throwsBefore = engine.Throws.Count;
        var low = float.MaxValue;
        engine.EngineSteam = Climb;
        engine.Run(600f, e => low = Math.Min(low, e.Pressure));

        var stoked = engine.Stoked - stokedBefore;
        var byHand = engine.CoalFired - firedBefore;
        var rounds = engine.Rounds().Skip(1).ToList();
        output.WriteLine($"stoked {stoked:F0} kg, by hand {byHand:F0} kg in {engine.Throws.Count - throwsBefore} throws; " +
                         $"pressure low {low:F2}; throttle {engine.StokerControls.Throttle:F2}, jets front {engine.StokerControls.LeftFront:F2} back {engine.StokerControls.LeftBack:F2}");
        Assert.True(engine.Fireman.Stoking);
        Assert.True(stoked > 4f * byHand, "the stoker does the work");
        Assert.All(rounds, r => Assert.True(r <= AutoFireman.LightRound));
        Assert.True(low >= AutoFireman.PressureFor(FiremanMode.Road, engine.SafetyValve) - 2f, $"pressure fell to {low:F2}");
    }

    [Fact]
    public void StandingHeShutsTheStokerAndLeavesTheMasterCracked()
    {
        var engine = new Footplate(stokerFeed: S282Stoker);
        engine.EngineSteam = Cruise;
        engine.Run(120f);
        engine.EngineSteam = 0f;
        engine.Standing = true;
        engine.Run(30f);
        Assert.False(engine.Fireman.Stoking);
        Assert.Equal(0f, engine.StokerControls.Throttle);
        Assert.Equal(AutoFireman.CrackedMaster, engine.StokerControls.MasterJet);
    }

    [Fact]
    public void AJammedStokerIsReversedUntilItClearsThenFeedsAgain()
    {
        var engine = new Footplate(stokerFeed: S282Stoker);
        engine.EngineSteam = Climb;
        engine.Run(120f);
        engine.Stoker!.Jam();
        var reversed = false;
        var cleared = -1f;
        engine.Run(30f, e =>
        {
            reversed |= e.StokerControls.Direction == StokerDirection.Reverse;
            if (cleared < 0f && !e.Stoker!.Jammed)
                cleared = e.Time;
        });
        var stoked = engine.Stoked;
        engine.Run(20f);
        output.WriteLine($"cleared after {cleared - 120f:F1} s; fed {engine.Stoked - stoked:F1} kg in the next 20 s");
        Assert.True(reversed);
        Assert.InRange(cleared - 120f, 0f, 20f);
        Assert.Equal(StokerDirection.Forward, engine.StokerControls.Direction);
        Assert.True(engine.Stoked > stoked);
    }

    [Fact]
    public void OnceTheEngineWorksHeFeedsWithThePumpAndStandingWithTheInjector()
    {
        // A pump of the injector's size, as a 5-SA beside a 10,000 gal/h injector.
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f);
        engine.EngineSteam = Cruise;
        var low = 1f;
        var high = 0f;
        // Half a minute's running, not two (tracker #99).
        Assert.Equal(30f, AutoFireman.PumpAfter);
        engine.Run(AutoFireman.PumpAfter - 5f);
        Assert.False(engine.Fireman.OnPump);
        engine.Run(10f);
        Assert.True(engine.Fireman.OnPump);
        engine.Run(600f, e =>
        {
            if (e.Time > AutoFireman.PumpAfter + 60f)
            {
                low = Math.Min(low, e.Glass);
                high = Math.Max(high, e.Glass);
            }
        });
        output.WriteLine($"on the pump {engine.Fireman.OnPump}, valve {engine.PumpValve:F2} ({engine.PumpFlow.State}, {engine.PumpFlow.WaterIn:F1} kg/s at {engine.PumpFlow.FeedTemperature:F0} C), " +
                         $"injector {engine.InjectorLever:F2}; glass {low:F2}-{high:F2}");
        Assert.True(engine.Fireman.OnPump);
        Assert.Equal(0f, engine.InjectorLever);
        Assert.True(engine.PumpValve > 0f);
        Assert.InRange(low, AutoFireman.GlassGoal - 0.1f, 1f);
        Assert.InRange(high, 0f, AutoFireman.GlassGoal + 0.1f);

        engine.EngineSteam = 0f;
        engine.Standing = true;
        engine.Run(AutoFireman.PumpDrop / 2f);
        Assert.True(engine.Fireman.OnPump);
        Assert.InRange(engine.PumpValve, 0f, AutoFireman.PumpDriftValve);
        engine.Run(AutoFireman.PumpDrop);
        Assert.False(engine.Fireman.OnPump);
        Assert.Equal(0f, engine.PumpValve);
    }

    [Fact]
    public void RunningLightWithSteamOnHeKeepsThePumpAndDriftingToo()
    {
        // Light engine with the throttle cracked: far under the work he
        // counted as working, which shut a warm pump (a player, 2026-10-16).
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f) { Throttle = 0.15f };
        engine.EngineSteam = 0.3f;
        var dropped = false;
        engine.Run(AutoFireman.PumpAfter + 60f);
        Assert.True(engine.Fireman.OnPump);
        engine.Run(600f, e => dropped |= !e.Fireman.OnPump);
        Assert.False(dropped, "he shut the pump running light with steam on");

        // Drifting, steam shut: he keeps the pump through the drift and never
        // changes feeds (tracker #99; until then he went back to the injector
        // after 15 s).
        engine.Throttle = 0f;
        engine.EngineSteam = 0f;
        var injector = 0f;
        engine.Run(180f, e =>
        {
            dropped |= !e.Fireman.OnPump;
            injector = Math.Max(injector, e.InjectorLever);
        });
        output.WriteLine($"drifting 3 min: on the pump throughout {!dropped}, the injector at most {injector:F2}, glass {engine.Glass:F2}");
        Assert.False(dropped, "he changed feeds drifting");
        Assert.Equal(0f, injector);
        // Drifting near the safety valve he soaks the heat up with feed, as ever.
        Assert.InRange(engine.Glass, AutoFireman.GlassGoal - 0.1f, AutoFireman.GlassSoak + 0.05f);

        // Steam on again, the pump carries on without a change of feeds.
        engine.Throttle = 0.6f;
        engine.EngineSteam = Climb;
        engine.Run(120f, e =>
        {
            dropped |= !e.Fireman.OnPump;
            injector = Math.Max(injector, e.InjectorLever);
        });
        Assert.False(dropped);
        Assert.Equal(0f, injector);
    }

    [Fact]
    public void AsTheSteamShutsThePumpIsChokedThenFedByTheGlassAgain()
    {
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f) { EngineSteam = Cruise };
        engine.Run(AutoFireman.PumpAfter + 60f);
        Assert.True(engine.Fireman.OnPump);
        // Drifting, the glass low, the pressure at his mark: he wants a good feed.
        var readings = engine.Readings;
        readings.Throttle = 0f;
        readings.Work = 0f;
        readings.Pressure = engine.Fireman.PressureTarget;
        readings.Glass = 0.3f;
        var most = 0f;
        FiremanActions a = default;
        for (var t = 0f; t < AutoFireman.PumpChokeTime - 1f; t += Footplate.Dt)
        {
            a = engine.Fireman.Step(Footplate.Dt, engine.Fire, readings);
            most = Math.Max(most, a.Pump);
        }
        Assert.True(engine.Fireman.OnPump);
        Assert.InRange(GlobeValve.PlugThrottling.Flow(most), 0.01f, AutoFireman.PumpDriftValve + 0.001f);
        for (var t = 0f; t < 20f; t += Footplate.Dt)
            a = engine.Fireman.Step(Footplate.Dt, engine.Fire, readings);
        Assert.True(engine.Fireman.OnPump);
        Assert.True(GlobeValve.PlugThrottling.Flow(a.Pump) > AutoFireman.PumpDriftValve, $"pump {a.Pump:F2} after the choke");
        // With the safety valve about to lift, soaking, he opens it wide at once.
        readings.Pressure = readings.SafetyValve - 0.1f;
        readings.Glass = 0.6f;
        for (var t = 0f; t < 10f; t += Footplate.Dt)
            a = engine.Fireman.Step(Footplate.Dt, engine.Fire, readings);
        Assert.Equal(1f, a.Pump);
    }

    [Fact]
    public void APumpHeardRacingIsChokedUnderWhereItRaces()
    {
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f) { EngineSteam = Cruise };
        engine.Run(AutoFireman.PumpAfter + 60f);
        Assert.True(engine.Fireman.OnPump);
        // The glass low with the pressure at his mark: he wants a good feed.
        var readings = engine.Readings;
        readings.Pump = FeedPumpState.Racing;
        readings.Pressure = engine.Fireman.PressureTarget;
        readings.Glass = 0.3f;
        FiremanActions a = default;
        for (var i = 0; i < 200; i++)
            a = engine.Fireman.Step(Footplate.Dt, engine.Fire, readings);
        Assert.True(engine.Fireman.OnPump);
        Assert.InRange(GlobeValve.PlugThrottling.Flow(a.Pump), 0.01f, AutoFireman.PumpDriftValve + 0.001f);
        // Not racing, the low glass opens it up.
        readings.Pump = FeedPumpState.Feeding;
        for (var i = 0; i < 200; i++)
            a = engine.Fireman.Step(Footplate.Dt, engine.Fire, readings);
        Assert.True(GlobeValve.PlugThrottling.Flow(a.Pump) > AutoFireman.PumpDriftValve, $"pump {a.Pump:F2}");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(1.56f)]
    public void UnderTheStartUpBoostHeKeepsTheFireUp(float stokerFeed)
    {
        var engine = new Footplate(coal: 30f, pressure: 5f, stokerFeed: stokerFeed) { Standing = true, StartupMultiplier = 10f };
        engine.SafetyValve = 25f;
        engine.Run(30f);
        var low = float.MaxValue;
        var counted = 0;
        engine.Run(150f, e =>
        {
            if (e.Pressure >= e.SafetyValve - 2f || !(e.Fireman.CoalTarget > 0f))
                return;
            counted++;
            low = Math.Min(low, e.Fire.CoalMass / e.Fireman.CoalTarget);
        });
        output.WriteLine($"stoker {stokerFeed}: the fire at least {low:P0} of his mark over {counted} steps, {engine.Pressure:F1} bar at the end, {engine.Throws.Count} throws");
        Assert.True(counted > 300, "the boiler reached the safety valve too soon to tell");
        Assert.True(engine.Fire.FireOn);
        Assert.True(low > 0.5f, $"the fire fell to {low:P0} of his mark");
    }

    [Fact]
    public void TurnedDownThePumpStillTurns()
    {
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f) { Throttle = 0.15f };
        engine.EngineSteam = 0.1f;
        engine.Run(AutoFireman.PumpAfter + 60f);
        Assert.True(engine.Fireman.OnPump);
        var stalled = 0;
        var least = 1f;
        engine.Run(900f, e =>
        {
            if (e.PumpValve > 0f)
                least = Math.Min(least, e.PumpValve);
            if (e.PumpValve > 0f && e.PumpValve <= e.Pump!.Spec.OpenThreshold)
                stalled++;
        });
        output.WriteLine($"least opening {least:P0}; steps with the pump stopped under his hand {stalled}");
        Assert.True(least < 0.2f, $"he never turned the pump down (least {least:P0})");
        Assert.Equal(0, stalled);
    }

    [Fact]
    public void APumpThatLosesItsSuctionIsShutAndTheInjectorFeedsUntilItIsTriedAgain()
    {
        var engine = new Footplate(injectorDelivery: 4.6f, pumpFeed: 4.2f);
        engine.EngineSteam = Cruise;
        engine.Run(AutoFireman.PumpAfter + 120f);
        Assert.True(engine.Fireman.OnPump);

        // The suction strainer choked: the pump draws nothing.
        engine.Pump!.Spec.LowSuctionWater = 2f * engine.TenderWater;
        var lost = false;
        var injectorFed = false;
        var low = 1f;
        engine.Run(50f, e =>
        {
            lost |= e.PumpFlow.State == FeedPumpState.LostSuction;
            injectorFed |= e.Injector.State == InjectorState.Working;
            low = Math.Min(low, e.Glass);
        });
        engine.Pump.Spec.LowSuctionWater = 300f;
        output.WriteLine($"lost suction {lost}; the injector fed {injectorFed}; glass low {low:F2}");
        Assert.True(lost);
        Assert.False(engine.Fireman.OnPump);
        Assert.True(injectorFed);
        Assert.Equal(0f, engine.PumpValve);
        Assert.True(low > AutoFireman.GlassGoal - 0.15f, $"the glass fell to {low:F2}");

        engine.Run(60f);
        Assert.True(engine.Fireman.OnPump);
    }

    private static FiremanReadings OnTheRoad(float pressure, float glass) => new FiremanReadings
    {
        Pressure = pressure, SafetyValve = 15f, Glass = glass, Work = .1f, FullWorkSteam = 6f, Throttle = .3f,
        Cutoff = .25f, TenderWater = 20000f, TenderCoal = 10000f, ShovelMass = 3f, HasPump = true, PumpFullFeed = 5f,
        InjectorStartPressure = 3.5f, InjectorFullFeed = 4f, InjectorCrack = .2f, InjectorLeast = .4f,
    };

    private static FireModel DeadFire() => new(Footplate.S282, null);

    private static FiremanActions Watch(AutoFireman man, FireModel fire, FiremanReadings r, float seconds)
    {
        FiremanActions a = default;
        for (var i = 0; i < seconds * 10f; i++)
            a = man.Step(.1f, fire, r);
        return a;
    }

    private static FireModel Burning() => FireTestKit.BurningFire(Footplate.S282, 30f, FireTestKit.CleanCoal);

    private static AutoFireman Pumping(out FiremanReadings r)
    {
        var man = new AutoFireman { Mode = FiremanMode.Road };
        r = OnTheRoad(13f, .4f);
        Assert.True(Watch(man, Burning(), r, 60f).Pump > 0f);
        return man;
    }

    [Fact]
    public void TheFireOutAMinuteHeShutsThePumpAndBurningAgainHeFeedsAsBefore()
    {
        var man = Pumping(out var r);
        r.Pressure = 2f;
        Assert.True(Watch(man, DeadFire(), r, AutoFiremanBase.FireOutFeeds - 5f).Pump > 0f);
        Assert.Equal(0f, Watch(man, DeadFire(), r, 10f).Pump);
        Assert.Equal(0f, Watch(man, DeadFire(), r, 600f).Pump);
        Assert.True(Watch(man, Burning(), r, 30f).Pump > 0f);
    }

    [Fact]
    public void AFireOutAMomentChangesNothing()
    {
        var man = Pumping(out var r);
        for (var i = 0; i < 5; i++)
        {
            Assert.True(Watch(man, DeadFire(), r, 40f).Pump > 0f);
            Assert.True(Watch(man, Burning(), r, 1f).Pump > 0f);
        }
    }

    [Fact]
    public void TheFireOutHeStillCoversTheCrownSheetWithThePumpOrTheInjector()
    {
        var man = Pumping(out var r);
        r.Pressure = 2f;
        Watch(man, DeadFire(), r, 120f);
        r.Glass = .2f;
        Assert.True(Watch(man, DeadFire(), r, 60f).Pump > 0f);
        // Covered, he shuts it again; on a descent he keeps more, as ever.
        r.Glass = .4f;
        Assert.Equal(0f, Watch(man, DeadFire(), r, 60f).Pump);
        r.GlassTiltLow = -.2f;
        Assert.True(Watch(man, DeadFire(), r, 60f).Pump > 0f);

        // Standing, the injector, while it has the steam.
        var standing = new AutoFireman { Mode = FiremanMode.Road };
        r = OnTheRoad(6f, .4f);
        r.Standing = true;
        r.Throttle = 0f;
        Assert.Equal(0f, Watch(standing, DeadFire(), r, 120f).Injector);
        r.Glass = .2f;
        Assert.True(Watch(standing, DeadFire(), r, 60f).Injector > 0f);
    }

    [Fact]
    public void UnderTheInjectorsStartPressureHeTakesThePumpUpOnlyForTheCrownSheet()
    {
        var man = new AutoFireman { Mode = FiremanMode.Road };
        var r = OnTheRoad(3f, .4f);
        Assert.Equal(0f, Watch(man, Burning(), r, 120f).Pump);
        Assert.False(man.OnPump);
        r.Pressure = 4f;
        Watch(man, Burning(), r, 1f);
        Assert.True(man.OnPump);

        var low = new AutoFireman { Mode = FiremanMode.Road };
        Assert.True(Watch(low, Burning(), OnTheRoad(3f, .2f), 60f).Pump > 0f);
    }
}
