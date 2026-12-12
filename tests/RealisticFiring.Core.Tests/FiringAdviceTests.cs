using System.Linq;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

 public class FiringAdviceTests
{
    private static readonly FireboxParameters S282 = new FireboxParameters(150f, 120f, 0.5f);
    private static readonly InjectorReading[] Feeding = { new InjectorReading(InjectorState.Working, 0.6f, true) };

    // A lit bed: each zone's burning coal, and clinker where given.
    private static FireModel Bed(float[] coal, float[]? clinker = null)
    {
        var fire = new FireModel(S282);
        var data = new float[GrateLayout.ZoneCount * 4];
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
        {
            data[i * 4 + 1] = coal[i];
            data[i * 4 + 3] = clinker?[i] ?? 0f;
        }
        Assert.True(fire.RestoreZones(true, data));
        return fire;
    }

    private static float[] Even(float kg) => Enumerable.Repeat(kg, GrateLayout.ZoneCount).ToArray();

    // A lit bed of burning coal with ash among it, each zone alike.
    private static FireModel Ashy(float coalKg, float ashKg)
    {
        var fire = new FireModel(S282);
        var data = new float[GrateLayout.ZoneCount * 4];
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
        {
            data[i * 4 + 1] = coalKg / GrateLayout.ZoneCount;
            data[i * 4 + 2] = ashKg / GrateLayout.ZoneCount;
        }
        Assert.True(fire.RestoreZones(true, data));
        return fire;
    }

    [Fact]
    public void AshBuildingOnTheGrateIsToldToShakeIt()
    {
        var ashy = Ashy(30f, 12f);
        Assert.True(FiringAdvice.WantsShake(ashy));
        var eased = FiringAdvice.ForCoal(ashy, 0.1f, 0.6f, Feeding, shakeKey: "Z");
        Assert.Equal(AdviceLevel.Watch, eased.Level);
        Assert.Equal("Ash is building on the grate: give it a shake with the throttle eased (half a stroke of the fire-dump lever, or Z).", eased.Text);
        // Working hard, a short rock (almost no fire lost) until the throttle can be eased.
        Assert.Contains("a short rock of the fire-dump lever now", FiringAdvice.ForCoal(ashy, 0.1f, 0.6f, Feeding, workingHard: true).Text);
        // With the ashpan half full, the pan first: shaking fills it.
        ashy.RestoreAshpan(10000f);
        Assert.Contains("empty the pan on a service or shed track, then shake the grate", FiringAdvice.ForCoal(ashy, 0.1f, 0.6f, Feeding).Text);
        // Little ash, or a fire starting under the accelerated startup: no shake.
        Assert.False(FiringAdvice.WantsShake(Ashy(30f, 5f)));
        Assert.DoesNotContain("shake", FiringAdvice.ForCoal(Ashy(30f, 5f), 0.1f, 0.6f, Feeding).Text);
        Assert.DoesNotContain("shake", FiringAdvice.ForCoal(Ashy(30f, 12f), 0.1f, 0.6f, Feeding, boilerPressure: 8f, boostedStart: true).Text);
        // The checklist reads the same rule (ShakeDue), so it holds the shake back during a start too.
        Assert.True(FiringAdvice.ShakeDue(Ashy(30f, 12f), boostedStart: false));
        Assert.False(FiringAdvice.ShakeDue(Ashy(30f, 12f), boostedStart: true));
    }

    [Fact]
    public void ClinkerToCleanComesBeforeAShake()
    {
        var fire = Bed(Even(5f), Even(6f));
        var data = fire.SaveZones();
        for (var i = 0; i < GrateLayout.ZoneCount; i++)
            data[i * 4 + 2] = 3f;
        Assert.True(fire.RestoreZones(true, data));
        Assert.True(FiringAdvice.WantsShake(fire) && FiringAdvice.WantsCleaning(fire));
        Assert.Equal("Clinker's building: clean the fire.", FiringAdvice.ForCoal(fire, 0.1f, 0.6f, Feeding).Text);
    }

    [Fact]
    public void RaisingSteamStandingAThickBedIsToldToKeepItThin()
    {
        // 40 kg on a 150 kg box at 2 bar, standing under the accelerated startup: natural draft can't burn it until
        // the blower has steam.
        var thick = Bed(Even(40f / GrateLayout.ZoneCount));
        var advice = FiringAdvice.ForCoal(thick, 0.1f, 0.6f, Feeding, boilerPressure: 2f, boostedStart: true);
        Assert.Equal(AdviceLevel.Watch, advice.Level);
        Assert.Contains("thin, bright fire until the blower has steam", advice.Text);
        // Moving or without the speedup, or with steam for the blower, or already thin: not that.
        Assert.DoesNotContain("blower has steam", FiringAdvice.ForCoal(thick, 0.1f, 0.6f, Feeding, boilerPressure: 2f, boostedStart: false).Text);
        Assert.DoesNotContain("blower has steam", FiringAdvice.ForCoal(thick, 0.1f, 0.6f, Feeding, boilerPressure: 8f, boostedStart: true).Text);
        Assert.DoesNotContain("blower has steam", FiringAdvice.ForCoal(Bed(Even(1f)), 0.1f, 0.6f, Feeding, boilerPressure: 2f, boostedStart: true).Text);
    }

    [Fact]
    public void ABoilerDamagedPastItsSafetyValveIsWarnedOf()
    {
        // Whole, it bursts at three times its lift: nothing to say.
        Assert.Null(FiringAdvice.Bursting(14f, 15f, 45f));
        var far = FiringAdvice.Bursting(9f, 15f, 12f);
        var near = FiringAdvice.Bursting(11f, 15f, 12f);
        Assert.Equal(AdviceLevel.Watch, far!.Value.Level);
        Assert.Equal(AdviceLevel.Act, near!.Value.Level);
        Assert.Contains("burst at 11.0 bar", near.Value.Text);
    }

    [Fact]
    public void AnEvenBedWithTheWaterInHandIsSteady()
    {
        var advice = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.6f, Feeding);
        Assert.Equal(AdviceLevel.Ok, advice.Level);
    }

    [Fact]
    public void AThinZoneIsNamedWithItsCoal()
    {
        var coal = Even(10f);
        coal[(int)GrateZone.FrontLeft] = 1.8f;
        var advice = FiringAdvice.ForCoal(Bed(coal), 0.1f, 0.6f, Feeding);
        Assert.Equal(AdviceLevel.Watch, advice.Level);
        Assert.Equal("Fire the front left: it's burning thin (1.8 kg).", advice.Text);
    }

    [Fact]
    public void AnEmptyGrateIsNotThin()
    {
        Assert.Equal(-1, FiringAdvice.ThinZone(Bed(Even(0f)).Zones));
    }

    [Fact]
    public void ClinkerAndAFullAshpanAskForBothAsTheFiremanWould()
    {
        var fire = Bed(Even(10f));
        var clinker = Even(0f);
        clinker[(int)GrateZone.Center] = 0.3f * fire.ReferenceZoneMass;
        fire = Bed(Even(10f), clinker);
        fire.RestoreAshpan(0.6f * fire.AshpanCapacity);
        Assert.True(FiringAdvice.WantsCleaning(fire));
        var advice = FiringAdvice.ForCoal(fire, 0.1f, 0.6f, Feeding);
        Assert.Contains("clean the fire and empty the pan", advice.Text);
    }

    [Fact]
    public void AHotInjectorComesBeforeTheFireInItsOwnValvesWords()
    {
        var coal = Even(10f);
        coal[0] = 1f;
        var withValve = FiringAdvice.ForCoal(Bed(coal), 0.1f, 0.6f, new[] { new InjectorReading(InjectorState.Hot, 0.6f, true) });
        var lever = FiringAdvice.ForCoal(Bed(coal), 0.1f, 0.6f, new[] { new InjectorReading(InjectorState.Hot, 0.2f, false) });
        Assert.Equal(AdviceLevel.Act, withValve.Level);
        Assert.Contains("hold the steam at Prime", withValve.Text);
        Assert.Contains("hold it cracked", lever.Text);
    }

    [Fact]
    public void NoWaterSaysWhichValveOrTheTender()
    {
        var shut = FiringAdvice.ForCoal(Bed(Even(10f)), 0f, 0.6f, new[] { new InjectorReading(InjectorState.NoWater, 0f, true) });
        var dry = FiringAdvice.ForCoal(Bed(Even(10f)), 0f, 0.6f, new[] { new InjectorReading(InjectorState.NoWater, 0.6f, true) });
        var tenderShut = FiringAdvice.ForCoal(Bed(Even(10f)), 0f, 0.6f, new[] { new InjectorReading(InjectorState.NoWater, 0.6f, true, tenderValveShut: true) });
        Assert.Contains("open the water valve", shut.Text);
        Assert.Contains("Tender's dry", dry.Text);
        Assert.Contains("open the tender water valve", tenderShut.Text);
    }

    [Fact]
    public void ALowGlassWantsTheInjector()
    {
        var advice = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.2f, new[] { new InjectorReading(InjectorState.Off, 0f, true) }, boilerPressure: 14f);
        Assert.Equal(AdviceLevel.Act, advice.Level);
        Assert.Contains("get the injector on", advice.Text);
    }

    [Fact]
    public void LowWaterAdviceFollowsPressureAndActualDelivery()
    {
        var cold = new FireModel(S282);
        var shut = new[] { new InjectorReading(InjectorState.Off, 0f, true, startPressure: 3.8f) };
        Assert.Contains("shed water hose", FiringAdvice.ForCoal(cold, 0f, 0.2f, shut, boilerPressure: 1f).Text);
        var warming = FiringAdvice.ForCoal(cold, 0f, 0.2f, shut, boilerPressure: 3.6f);
        Assert.Contains("hand pump", warming.Text);
        Assert.DoesNotContain("hose", warming.Text);
        var fire = Bed(Even(10f));
        var priming = new[] { new InjectorReading(InjectorState.Priming, 0.3f, true) };
        Assert.Contains("Keep priming", FiringAdvice.ForCoal(fire, 0f, 0.2f, priming, boilerPressure: 14f).Text);
        Assert.Contains("overflow", FiringAdvice.ForCoal(fire, 0f, 0.2f, Feeding, boilerPressure: 14f).Text);
        foreach (var injectors in new[] { shut, Feeding })
            Assert.Contains("Water is coming in", FiringAdvice.ForCoal(fire, 0f, 0.2f, injectors, boilerPressure: 14f, waterComingIn: true).Text);
        var oil = Running;
        oil.GlassLevel = 0.2f;
        oil.WaterComingIn = true;
        Assert.Contains("Wait for the glass", FiringAdvice.ForOil(oil).Text);
        oil.FireOn = true;
        Assert.Contains("Ease off", FiringAdvice.ForOil(oil).Text);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ColdStartShowsTheAssignedHandPumpKey(bool oil, bool lighter)
    {
        var s = new ChecklistSnapshot { IsOil = oil, LighterLightsCoal = lighter, HandPumpKey = "Ctrl + P" };
        var id = oil ? ChecklistId.OilColdStart : ChecklistId.CoalColdStart;
        Assert.Contains("hold Ctrl + P", FiringChecklists.Evaluate(s, id).Steps[0].How);
        s.HandPumpKey = "";
        Assert.Contains("bind Hand pump", FiringChecklists.Evaluate(s, id).Steps[0].How);
    }

    [Fact]
    public void ADeadFireSaysSo()
    {
        var fire = new FireModel(S282);
        var advice = FiringAdvice.ForCoal(fire, 0f, 0.6f, Feeding);
        Assert.Contains("The fire's out", advice.Text);
    }

    private static OilReading Cold => new OilReading { BoilerPressure = 1f, OilTemperature = 20f, GlassLevel = 0.7f };

    [Fact]
    public void LightingExplainsTheDoorAndFiremanWithoutDemandingShopSteamOnAHotBoiler()
    {
        var oil = Cold;
        oil.BoilerPressure = 20f;
        oil.OilTemperature = 60f;
        oil.BlowerOn = oil.AtomizerOpen = true;
        Assert.Equal(0, FiringAdvice.ForOil(oil).LightingStep);
        Assert.Contains("open the main fire door", FiringAdvice.ForOil(oil).Text);
        oil.FiremanActive = true;
        Assert.Contains("fireman Off", FiringAdvice.ForOil(oil).Text);
        oil.Torch = 20f;
        Assert.StartsWith("Lit: crack", FiringAdvice.ForOil(oil).Text);
        oil.Torch = 0f;
        oil.BrickTemperature = OilFire.BrickRelights + 10f;
        Assert.Contains("brick's hot", FiringAdvice.ForOil(oil).Text);
        oil.BrickTemperature = OilFire.ColdBrick;
        oil.FiremanActive = false;
        oil.DoorOpening = 1f;
        Assert.Contains("burning oiled rag", FiringAdvice.ForOil(oil).Text);
        Assert.Contains("do not pool oil first", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void LightingAnOilFireGoesStepByStep()
    {
        var oil = Cold;
        Assert.Equal(1, FiringAdvice.ForOil(oil).LightingStep);
        oil.OnSteamLine = true;
        var warm = FiringAdvice.ForOil(oil);
        Assert.Equal(2, warm.LightingStep);
        Assert.StartsWith("Step 2 of 5, warm the oil", warm.Text);
        oil.OilTemperature = 50f;
        oil.Vapor = 0.2f;
        Assert.Equal(3, FiringAdvice.ForOil(oil).LightingStep);
        oil.Vapor = 0f;
        Assert.Equal(4, FiringAdvice.ForOil(oil).LightingStep);
        oil.BlowerOn = oil.AtomizerOpen = true;
        Assert.Equal(5, FiringAdvice.ForOil(oil).LightingStep);
        oil.Torch = 20f;
        Assert.StartsWith("Lit: crack the firing valve now", FiringAdvice.ForOil(oil).Text);

        var steps = FiringAdvice.Steps(oil);
        Assert.Equal(FiringAdvice.LightingSteps, steps.Count);
        Assert.True(steps.Take(4).All(s => s.Done));
        Assert.True(steps[4].Current);
    }

    // A running engine, its fire just out, brick and boiler hot (tracker #147).
    private static OilReading Running => new OilReading
    {
        BoilerPressure = 15f, OilTemperature = 60f, GlassLevel = 0.6f, BrickTemperature = 1000f, BlowerOn = true, FiringValve = 0.4f, FeedRate = 0.3f,
    };

    private static void NoColdStart(OilReading oil)
    {
        Assert.False(FiringAdvice.IsCold(oil));
        var advice = FiringAdvice.ForOil(oil);
        Assert.Equal(0, advice.LightingStep);
        Assert.DoesNotContain("Step ", advice.Text);
        var s = new ChecklistSnapshot { IsOil = true, GlassLevel = oil.GlassLevel, Oil = oil };
        Assert.NotEqual(ChecklistId.OilColdStart, FiringChecklists.AutoSelect(s));
        Assert.True(FiringChecklists.Evaluate(s, ChecklistId.OilColdStart).Steps.Skip(1).All(step => step.Done));
    }

    [Fact]
    public void AShutAtomizerOnARunningOilFireIsNotAColdStart()
    {
        var oil = Running;
        NoColdStart(oil);
        Assert.Equal(OilOut.Unburned, FiringAdvice.Out(oil));
        Assert.Contains("open the atomizer now", FiringAdvice.ForOil(oil).Text);
        oil.Vapor = 0.5f;
        Assert.Contains("Shut the firing valve and clear the box", FiringAdvice.ForOil(oil).Text);
        Assert.DoesNotContain("open the atomizer", FiringAdvice.ForOil(oil).Text);
        // Reopened over the vapor: it clears first; and with the valve shut, too.
        oil.AtomizerOpen = true;
        oil.Atomizing = 2f;
        Assert.Equal(OilOut.NotClear, FiringAdvice.Out(oil));
        Assert.Contains("shut the firing valve and blow it out", FiringAdvice.ForOil(oil).Text);
        oil.FiringValve = oil.FeedRate = 0f;
        Assert.Contains(": blow it out", FiringAdvice.ForOil(oil).Text);
        oil.Vapor = 0f;
        NoColdStart(oil);
        Assert.Equal(AdviceLevel.Ok, FiringAdvice.ForOil(oil).Level);
        Assert.Contains("crack the firing valve and she relights", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void AnOilFireShutOffOnPurposeGetsACalmLine()
    {
        var oil = Running;
        oil.FiringValve = oil.FeedRate = 0f;
        NoColdStart(oil);
        Assert.Equal(OilOut.ShutOff, FiringAdvice.Out(oil));
        Assert.Equal(AdviceLevel.Ok, FiringAdvice.ForOil(oil).Level);
        oil.GlassLevel = 0.1f;
        Assert.Contains("injector on before you relight", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void ASteamedEngineWithCoolBrickIsRelitWithTheTorch()
    {
        var oil = Running;
        oil.BrickTemperature = 500f;
        oil.FiringValve = oil.FeedRate = 0f;
        NoColdStart(oil);
        var text = FiringAdvice.ForOil(oil).Text;
        Assert.Contains("burning oiled rag", text);
        Assert.Contains("atomizer cracked", text);
        Assert.DoesNotContain("warm", text);
        Assert.DoesNotContain("steam for the burner", text);
        oil.OilTemperature = 20f;
        Assert.Contains("too cold to run", FiringAdvice.ForOil(oil).Text);
        // Cool brick and little steam: cold again, with the five steps.
        oil.BoilerPressure = 3f;
        Assert.Equal(OilOut.Cold, FiringAdvice.Out(oil));
        Assert.Equal(2, FiringAdvice.ForOil(oil).LightingStep);
    }

    [Fact]
    public void HotBrickWithNoSteamOilOrTooMuchDraftSaysSo()
    {
        var oil = Running;
        oil.AtomizerOpen = true;
        oil.Atomizing = 2f;
        Assert.Equal(OilOut.BlownOut, FiringAdvice.Out(oil));
        oil.FeedRate = 0f;
        Assert.Equal(OilOut.NoOil, FiringAdvice.Out(oil));
        oil.BoilerPressure = 1f;
        Assert.Equal(OilOut.NoSteam, FiringAdvice.Out(oil));
        NoColdStart(oil);
        oil.FireOn = true;
        Assert.Equal(OilOut.Lit, FiringAdvice.Out(oil));
    }

    // Audit 2026-11-09: the lighting steps came before any look at the glass.
    [Fact]
    public void AnOilFireIsNotLitOverAnEmptyGlass()
    {
        var oil = Cold;
        oil.GlassLevel = 0.1f;
        var advice = FiringAdvice.ForOil(oil);
        Assert.Equal(AdviceLevel.Act, advice.Level);
        Assert.Contains("fill her before you light", advice.Text);
        Assert.Equal(0, advice.LightingStep);
    }

    [Fact]
    public void OverheatedOilIsToldToShutTheHeater()
    {
        var oil = new OilReading { FireOn = true, BoilerPressure = 15f, GlassLevel = 0.6f, StackSmoke = 0.7f, Injectors = Feeding, OilTemperature = OilFire.HotOil + 15f };
        var advice = FiringAdvice.ForOil(oil);
        Assert.Equal(AdviceLevel.Act, advice.Level);
        Assert.Contains("Shut the OIL HEATER", advice.Text);
        oil.OilTemperature = OilFire.HotOil - 5f;
        Assert.Contains("too much oil for the air", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void AnInjectorWaitingForPressureSaysSo()
    {
        var waiting = new[] { new InjectorReading(InjectorState.LowPressure, 1f, true) };
        var advice = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.2f, waiting);
        Assert.Contains("Too little steam for the injector", advice.Text);
        Assert.DoesNotContain("get the injector on", advice.Text);
        // A worse trouble on the other injector comes first.
        var both = new[] { waiting[0], new InjectorReading(InjectorState.Broken, 1f, true) };
        Assert.Contains("jet broke", FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.6f, both).Text);
    }

    [Fact]
    public void ADeadEngineAwayFromAStandIsTowedToOne()
    {
        var text = FiringAdvice.ForOil(Cold).Text;
        Assert.Contains("tow her to a roundhouse stall or engine shed", text);
        Assert.DoesNotContain("SHOP STEAM", text);
    }

    [Fact]
    public void ADeadEngineByAStandIsToldToPlugInItsLine()
    {
        var oil = Cold;
        oil.StandNearby = true;
        var text = FiringAdvice.ForOil(oil).Text;
        Assert.Contains("plug the stand's blower line into the fitting on the smokebox", text);
        Assert.DoesNotContain("SHOP STEAM", text);
        Assert.Contains("stand's blower line", FiringAdvice.Steps(oil)[0].How);
    }

    [Fact]
    public void AnEngineOnItsOwnSteamIsToldToTakeTheLineOff()
    {
        var oil = new OilReading { FireOn = true, BoilerPressure = 8f, GlassLevel = 0.6f, StackSmoke = 0.15f, Injectors = Feeding, OnSteamLine = true, SteamLineOpening = 1f };
        Assert.Contains("take its line off", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void ALitBurnerIsReadAtTheStack()
    {
        var oil = new OilReading { FireOn = true, BoilerPressure = 15f, GlassLevel = 0.6f, StackSmoke = 0.05f, Injectors = Feeding };
        Assert.Contains("too much air", FiringAdvice.ForOil(oil).Text);
        oil.StackSmoke = 0.7f;
        Assert.Equal(AdviceLevel.Act, FiringAdvice.ForOil(oil).Level);
        oil.StackSmoke = 0.15f;
        Assert.Equal(AdviceLevel.Ok, FiringAdvice.ForOil(oil).Level);
        oil.OnSteamLine = true;
        oil.SteamLineOpening = 1f;
        Assert.Contains("shut the stand's valve", FiringAdvice.ForOil(oil).Text);
    }

    [Fact]
    public void Drifting_hooked_up_says_to_drop_the_reverser_and_whether_snifting_valves_spare_it()
    {
        var bare = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.6f, Feeding, driftingHookedUp: true);
        Assert.Equal(AdviceLevel.Watch, bare.Level);
        Assert.Contains("drop the reverser to full gear", bare.Text);
        Assert.DoesNotContain("snifting", bare.Text);
        var snifting = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.6f, Feeding, driftingHookedUp: true, sniftingOpen: true);
        Assert.Equal(AdviceLevel.Watch, snifting.Level);
        Assert.Contains("snifting valves spare most of it", snifting.Text);
        Assert.Contains("drop the reverser to full gear", snifting.Text);
        var valve = FiringAdvice.ForCoal(Bed(Even(10f)), 0.1f, 0.6f, Feeding, driftingHookedUp: true, driftingValve: true);
        Assert.Contains("open the drifting valve", valve.Text);
    }
}
