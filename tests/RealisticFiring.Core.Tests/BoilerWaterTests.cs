using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

 public class BoilerWaterTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public BoilerWaterTests(Xunit.Abstractions.ITestOutputHelper output) => this.output = output;

    private const float Water = 8000f;
    private const float Evaporation = 3f;
    private const float Dt = 0.1f;

    // Works the boiler with the feed replacing what boils off, blowing down
    // the given share of the feed in three-second bursts at 100 kg/s.
    private static void Run(BoilerWater water, float boilerfuls, float work = 1f, float fullness = 0.5f, float blowdownShare = 0f)
    {
        var seconds = boilerfuls * Water / Evaporation;
        var owed = 0f;
        var burst = 0f;
        for (var t = 0f; t < seconds; t += Dt)
        {
            var fed = Evaporation * Dt;
            owed += fed * blowdownShare;
            if (burst <= 0f && owed >= 300f)
                burst = 3f;
            var blown = 0f;
            if (burst > 0f)
            {
                blown = 100f * Dt;
                owed -= blown;
                burst -= Dt;
                fed += blown;
            }
            water.Step(Dt, new BoilerWaterInputs { WaterMass = Water, Fed = fed, BlownDown = blown, Work = work, Fullness = fullness });
        }
    }

    private static void Stand(BoilerWater water, float seconds, float work = 0f, float fullness = 0.5f)
    {
        for (var t = 0f; t < seconds; t += Dt)
            water.Step(Dt, new BoilerWaterInputs { WaterMass = Water, Work = work, Fullness = fullness });
    }

    [Fact]
    public void SolidsConcentrateByTheFeedWithEachBoilerfulEvaporated()
    {
        var water = new BoilerWater(FeedWaterQuality.Average, Water);
        Assert.Equal(water.FeedConcentration, water.FoamingConcentration, 1f);

        Run(water, boilerfuls: 3f);

        Assert.Equal(4f * water.FeedConcentration, water.FoamingConcentration, 0.02f * 4f * water.FeedConcentration);
        Assert.Equal(4f * (1f - BoilerWater.SludgeShare) * water.FeedConcentration, water.Concentration, 0.02f * 4f * water.FeedConcentration);
    }

    [Fact]
    public void AverageWaterStaysQuietForSeveralBoilerfulsThenFoams()
    {
        var water = new BoilerWater(FeedWaterQuality.Average, Water);

        Run(water, boilerfuls: 5f);
        Assert.Equal(0f, water.Foam);

        Run(water, boilerfuls: 7f);
        Assert.True(water.Foam > 0.5f, $"foam {water.Foam:F2} at {water.FoamingConcentration:F0} ppm");
    }

    [Fact]
    public void BadWaterFoamsWithinAFewBoilerfuls()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);

        Run(water, boilerfuls: 1.5f);
        Assert.Equal(0f, water.Foam);

        Run(water, boilerfuls: 2.5f);
        Assert.True(water.Foam > 0.6f, $"foam {water.Foam:F2} at {water.FoamingConcentration:F0} ppm");
    }

    [Fact]
    public void GoodWaterStaysQuietAllDay()
    {
        var water = new BoilerWater(FeedWaterQuality.Good, Water);

        Run(water, boilerfuls: 12f);

        Assert.Equal(0f, water.Foam);
    }

    [Fact]
    public void EasingTheThrottleSettlesTheFoamAndHighWaterRaisesIt()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        Run(water, boilerfuls: 3f);
        var working = water.Foam;

        Stand(water, 10f, work: 0.1f);
        Assert.True(water.Foam < 0.6f * working, $"foam {working:F2} -> {water.Foam:F2} with the throttle eased");

        Stand(water, 30f, work: 0.5f, fullness: 0.5f);
        var halfGlass = water.Foam;
        Stand(water, 30f, work: 0.5f, fullness: 0.95f);
        Assert.True(water.Foam > 1.4f * halfGlass, $"foam {halfGlass:F2} at half a glass, {water.Foam:F2} near the top");
    }

    [Fact]
    public void TheGlassShowsFoamBeforeWaterIsCarriedOver()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        while (water.Foam < 0.1f)
            Run(water, boilerfuls: 0.02f);

        var low = float.MaxValue;
        var high = float.MinValue;
        for (var t = 0f; t < 5f; t += Dt)
        {
            Stand(water, Dt, work: 1f);
            low = Math.Min(low, water.GlassRise);
            high = Math.Max(high, water.GlassRise);
        }
        Assert.True(high - low > 0.012f, $"the glass surges {high - low:F3} with foam {water.Foam:F2}");
        Assert.True(water.Carryover < 0.015f, $"carryover {water.Carryover:F3} with foam {water.Foam:F2}");

        Run(water, boilerfuls: 3f);
        Assert.True(water.Carryover > 0.2f, $"carryover {water.Carryover:F3} with foam {water.Foam:F2}");
    }

    [Fact]
    public void SludgeSettlesStandingAndHardWorkStirsItUp()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        Run(water, boilerfuls: 2f);
        var stirred = water.FoamingConcentration;

        Stand(water, 3600f);
        Assert.True(water.SettledSludge > 3f * water.SuspendedSludge, $"settled {water.SettledSludge:F2} kg, suspended {water.SuspendedSludge:F2} kg after standing");
        Assert.True(water.FoamingConcentration < 0.85f * stirred);

        Stand(water, 900f, work: 1f);
        Assert.True(water.SuspendedSludge > 3f * water.SettledSludge, $"settled {water.SettledSludge:F2} kg, suspended {water.SuspendedSludge:F2} kg after hard work");
        Assert.Equal(stirred, water.FoamingConcentration, 0.02f * stirred);
    }

    [Fact]
    public void RunningBlowdownsHoldTheWaterDownButNeverMakeItFresh()
    {
        var neglected = new BoilerWater(FeedWaterQuality.Average, Water);
        var tended = new BoilerWater(FeedWaterQuality.Average, Water);

        Run(neglected, boilerfuls: 20f);
        Run(tended, boilerfuls: 20f, blowdownShare: 0.2f);

        Assert.True(neglected.Foam > 0.9f);
        Assert.Equal(0f, tended.Foam);
        Assert.True(tended.FoamingConcentration > 3f * tended.FeedConcentration, $"{tended.FoamingConcentration:F0} ppm");
    }

    [Fact]
    public void ShortBurstsTakeMoreSludgeThanOneLongBlow()
    {
        float SludgeLeft(bool bursts)
        {
            var water = new BoilerWater(FeedWaterQuality.Bad, Water);
            Run(water, boilerfuls: 2f);
            Stand(water, 3600f);
            var blown = 0f;
            for (var t = 0f; blown < 900f; t += Dt)
            {
                var open = !bursts || t % 9f < 3f;
                var kg = open ? 100f * Dt : 0f;
                blown += kg;
                water.Step(Dt, new BoilerWaterInputs { WaterMass = Water - blown, BlownDown = kg, Fullness = 0.5f });
            }
            return water.SettledSludge;
        }

        var bursts = SludgeLeft(bursts: true);
        var longBlow = SludgeLeft(bursts: false);
        Assert.True(bursts < 0.7f * longBlow, $"settled sludge left {bursts:F2} kg after bursts, {longBlow:F2} kg after one long blow");
    }

    [Fact]
    public void DrainingAndRefillingFreshensTheWaterButLeavesTheSediment()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        Run(water, boilerfuls: 3f);
        Stand(water, 3600f);
        var sediment = water.SettledSludge;

        for (var mass = Water; mass > 0f; mass -= 100f * Dt)
            water.Step(Dt, new BoilerWaterInputs { WaterMass = Math.Max(0f, mass - 100f * Dt), BlownDown = Math.Min(mass, 100f * Dt) });
        for (var mass = 0f; mass < Water; mass += 15f * Dt)
            water.Step(Dt, new BoilerWaterInputs { WaterMass = mass + 15f * Dt, Fed = 15f * Dt });

        Assert.Equal((1f - BoilerWater.SludgeShare) * water.FeedConcentration, water.Concentration, 0.05f * water.FeedConcentration);
        Assert.True(water.SettledSludge > 0.2f * sediment, $"sediment {sediment:F2} -> {water.SettledSludge:F2} kg");
    }

    [Fact]
    public void AWashoutMakesItAllFresh()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        Run(water, boilerfuls: 4f);
        Stand(water, 600f);

        water.Washout(Water);

        Assert.Equal(0f, water.SettledSludge);
        Assert.Equal(0f, water.Foam);
        Assert.Equal(water.FeedConcentration, water.FoamingConcentration, 1f);
    }

    [Fact]
    public void ACleanerFeedFreshensTheWaterOnlyAsItIsUsed()
    {
        var water = new BoilerWater(FeedWaterQuality.Bad, Water);
        Run(water, boilerfuls: 2f);
        var before = water.FoamingConcentration;

        water.Quality = FeedWaterQuality.Good;

        Assert.Equal(before, water.FoamingConcentration);
    }

    private static BoilerWater At(float pace, FeedWaterQuality quality = FeedWaterQuality.Average) =>
        new BoilerWater(quality, Water) { Pace = pace };

    [Theory]
    [InlineData(2f)]
    [InlineData(4f)]
    [InlineData(8f)]
    public void AFasterPaceConcentratesThatManyTimesSooner(float pace)
    {
        var life = At(1f);
        var fast = At(pace);

        Run(life, boilerfuls: 4f);
        Run(fast, boilerfuls: 4f / pace);

        Assert.Equal(life.FoamingConcentration, fast.FoamingConcentration, 0.03f * life.FoamingConcentration);
        Assert.Equal(life.Concentration, fast.Concentration, 0.03f * life.Concentration);
    }

    [Theory]
    [InlineData(FeedWaterQuality.Average, 0.2f)]
    [InlineData(FeedWaterQuality.Bad, 0.35f)]
    public void TheSameShareBlownDownHoldsTheSameWaterAtAnyPace(FeedWaterQuality quality, float share)
    {
        var life = At(1f, quality);
        Run(life, boilerfuls: 40f, blowdownShare: share);
        foreach (var pace in new[] { 4f, 8f })
        {
            var fast = At(pace, quality);
            Run(fast, boilerfuls: 40f / pace, blowdownShare: share);
            Assert.Equal(life.FoamingConcentration, fast.FoamingConcentration, 0.1f * life.FoamingConcentration);
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(4f)]
    [InlineData(8f)]
    public void AtAnyPaceADrainAndRefillFreshensTheWaterAndAFillCountsOnce(float pace)
    {
        var water = At(pace, FeedWaterQuality.Bad);
        Run(water, boilerfuls: 3f / pace);
        Stand(water, 3600f);
        var sediment = water.SettledSludge;

        for (var mass = Water; mass > 0f; mass -= 100f * Dt)
        {
            water.Step(Dt, new BoilerWaterInputs { WaterMass = Math.Max(0f, mass - 100f * Dt), BlownDown = Math.Min(mass, 100f * Dt) });
            Assert.True(water.Solids >= 0f && water.SuspendedSludge >= 0f && water.SettledSludge >= 0f);
        }
        for (var mass = 0f; mass < Water; mass += 15f * Dt)
            water.Step(Dt, new BoilerWaterInputs { WaterMass = mass + 15f * Dt, Fed = 15f * Dt });

        Assert.Equal((1f - BoilerWater.SludgeShare) * water.FeedConcentration, water.Concentration, 0.05f * water.FeedConcentration);
        Assert.True(water.SettledSludge > 0.2f * sediment, $"sediment {sediment:F2} -> {water.SettledSludge:F2} kg");
    }

    [Fact]
    public void BoilingDownAndFillingUpAgainCountsTheSameAsFeedingSteadily()
    {
        var steady = At(4f);
        Run(steady, boilerfuls: 1f);

        // A fifth boiled away, then fed back, five times over.
        var cycled = At(4f);
        for (var cycle = 0; cycle < 5; cycle++)
        {
            for (var mass = Water; mass > 0.8f * Water; mass -= Evaporation * Dt)
                cycled.Step(Dt, new BoilerWaterInputs { WaterMass = mass - Evaporation * Dt, Work = 1f, Fullness = 0.5f });
            for (var mass = 0.8f * Water; mass < Water; mass += 10f * Dt)
                cycled.Step(Dt, new BoilerWaterInputs { WaterMass = mass + 10f * Dt, Fed = 10f * Dt, Work = 1f, Fullness = 0.5f });
        }

        Assert.Equal(steady.FoamingConcentration, cycled.FoamingConcentration, 0.05f * steady.FoamingConcentration);
    }

    [Fact]
    public void WaterTheGameTakesOutAtOnceAddsNoSolids()
    {
        var water = At(8f);
        Run(water, boilerfuls: 0.2f);
        var held = water.Solids + water.SuspendedSludge + water.SettledSludge;

        water.Step(Dt, new BoilerWaterInputs { WaterMass = 100f });

        Assert.Equal(held, water.Solids + water.SuspendedSludge + water.SettledSludge, 4);
    }

    // The S282's 11.4 t at a steady rate, the feed keeping up, never blown
    // down: hours until it foams, and until its gauge glass, never blown
    // through, grows sluggish; NaN past a day.
    private static (float Foams, float Sluggish) Neglected(FeedWaterQuality quality, float pace, float steam)
    {
        const float mass = 11400f;
        const float dt = 0.5f;
        var water = new BoilerWater(quality, mass) { Pace = pace };
        var glass = new GaugeGlassChoke();
        var foams = float.NaN;
        var sluggish = float.NaN;
        for (var t = 0f; t < 86400f && (float.IsNaN(foams) || float.IsNaN(sluggish)); t += dt)
        {
            water.Step(dt, new BoilerWaterInputs { WaterMass = mass, Fed = steam * dt, Work = steam / 6f, Fullness = 0.5f });
            glass.Step(dt, new GaugeGlassChokeInputs
            {
                SurfaceLevel = 0.8f, GlassBottom = 0.63f, GlassTop = 0.96f, ImpuritiesEnabled = true,
                FoamingConcentration = water.FoamingConcentration, SuspendedSludgePpm = water.SuspendedSludge / mass * 1e6f,
                Foam = water.Foam, Work = steam / 6f, Pressure = 14f, Boiling = true,
            });
            if (float.IsNaN(foams) && water.FoamingConcentration >= BoilerWater.FoamOnsetPpm)
                foams = t / 3600f;
            if (float.IsNaN(sluggish) && glass.Choke >= GaugeGlassChoke.SluggishThreshold)
                sluggish = t / 3600f;
        }
        return (foams, sluggish);
    }

    [Fact]
    public void AtTheDefaultPaceNeglectedAverageWaterFoamsInAboutTwoHoursOfModerateWork()
    {
        var pace = new BoilerWater(FeedWaterQuality.Average, 1f) { Pace = 4f }.Pace;
        var moderate = Neglected(FeedWaterQuality.Average, pace, 3.03f);
        var hard = Neglected(FeedWaterQuality.Average, pace, 4.75f);
        output.WriteLine($"MEASURED x{pace}: 3.03 kg/s foams {moderate.Foams:F2} h, 4.75 kg/s foams {hard.Foams:F2} h");
        Assert.InRange(moderate.Foams, 1.6f, 2.4f);
        Assert.InRange(hard.Foams, 0.8f, 1.4f);
    }

    [Fact]
    public void ThePaceBringsFoamInStepAndAChokingGlassSoonerByLess()
    {
        foreach (var quality in new[] { FeedWaterQuality.Good, FeedWaterQuality.Average, FeedWaterQuality.Bad })
        foreach (var pace in new[] { 1f, 2f, 4f, 6f, 8f })
        {
            var light = Neglected(quality, pace, 2f);
            var hard = Neglected(quality, pace, 4f);
            output.WriteLine($"TABLE {quality} x{pace}: 2 kg/s foams {light.Foams:F2} h, glass sluggish {light.Sluggish:F2} h; 4 kg/s foams {hard.Foams:F2} h, glass sluggish {hard.Sluggish:F2} h");
        }
        var life = Neglected(FeedWaterQuality.Average, 1f, 2f);
        var four = Neglected(FeedWaterQuality.Average, 4f, 2f);
        Assert.Equal(life.Foams / 4f, four.Foams, 0.03f * life.Foams);
        Assert.InRange(four.Foams, 2.8f, 3.3f);
        // The glass chokes on its own clock once the water is dirty, not the pace's: sooner at a faster pace, but by
        // less, so from about 4 times on the water foams as soon as the glass grows sluggish.
        Assert.True(life.Sluggish < life.Foams && four.Sluggish > four.Foams);
        Assert.True(four.Sluggish > 0.25f * life.Sluggish && four.Sluggish > 1f, $"{four.Sluggish:F2} h to {life.Sluggish:F2} h");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(4f)]
    [InlineData(8f)]
    public void TheFiremanHoldsTheWaterAtAnyPace(float pace)
    {
        var engine = new Footplate(injectorDelivery: 6f) { EngineSteam = 2f };
        engine.Impurities = new BoilerWater(FeedWaterQuality.Average, 12000f) { Pace = pace };
        engine.Impurities.Restore(2100e-6f * 10000f, 0f, 900e-6f * 10000f, 10000f);
        var blown = 0f;
        var fed = 0f;
        var most = 0f;
        var foam = 0f;
        var least = 1f;
        engine.Run(7200f, e =>
        {
            blown += e.Blowdown > 0f ? 20f * Footplate.Dt : 0f;
            fed += 2f * Footplate.Dt;
            most = Math.Max(most, e.Impurities!.Concentration);
            foam = Math.Max(foam, e.Impurities.Foam);
            least = Math.Min(least, e.Glass);
        });
        output.WriteLine($"pace {pace}: blew {blown:F0} kg against {fed:F0} kg of steam ({blown / fed:P0}), dissolved at most {most:F0} ppm, at the end {engine.Impurities.Concentration:F0} " +
                         $"({engine.Impurities.FoamingConcentration:F0} foaming), foam at most {foam:F2}, glass at least {least:F2}");
        Assert.True(most < 2600f, $"{most:F0} ppm");
        Assert.True(least > 0.2f, $"glass {least:F2}");
    }
}

/// <summary>The fusible plug and the low-water alarm.</summary>
public class FusiblePlugTests
{
    private const float Dt = 0.1f;
    private const float WaterTemperature = 198f;

    // The stock crown sheet: the water's temperature while covered, heating
    // toward the fire's with a 60-second time constant while bared.
    private static float Crown(float crown, bool bared, float fire = 1000f) =>
        crown + ((bared ? Math.Max(WaterTemperature, fire) : WaterTemperature) - crown) * Dt / 60f;

    [Fact]
    public void ACoveredPlugHolds()
    {
        var plug = new FusiblePlug(WaterTemperature);
        var crown = WaterTemperature;
        for (var t = 0f; t < 3600f; t += Dt)
        {
            crown = Crown(crown, bared: false);
            plug.Step(Dt, false, crown, WaterTemperature);
        }
        Assert.False(plug.Melted);
    }

    [Fact]
    public void ABaredPlugMeltsInSeveralSeconds()
    {
        var plug = new FusiblePlug(WaterTemperature);
        var crown = WaterTemperature;
        var t = 0f;
        while (!plug.Melted && t < 120f)
        {
            crown = Crown(crown, bared: true);
            plug.Step(Dt, true, crown, WaterTemperature);
            t += Dt;
        }
        Assert.InRange(t, 5f, 15f);
        Assert.True(crown < 600f, "it melts long before the crown sheet fails");
    }

    [Fact]
    public void ASurgeOffTheCrownDoesNotMeltIt()
    {
        var plug = new FusiblePlug(WaterTemperature);
        var crown = WaterTemperature;
        for (var t = 0f; t < 60f; t += Dt)
        {
            var bared = t % 20f < 2f;
            crown = Crown(crown, bared);
            plug.Step(Dt, bared, crown, WaterTemperature);
        }
        Assert.False(plug.Melted);
    }

    [Fact]
    public void OverATimeSkipItLagsTheCoolingCrownAsItDoesInPlay()
    {
        // A crown just bared and hot, the plug not yet: a short skip leaves it cooler than the sheet.
        Assert.InRange(FusiblePlug.CoolingWith(WaterTemperature, 260f, 60f, WaterTemperature, true, 1f), WaterTemperature + 3f, WaterTemperature + 7f);
        // As step by step, whichever way it goes.
        foreach (var bared in new[] { true, false })
        {
            var plug = new FusiblePlug(210f);
            var crown = 230f;
            for (var t = 0f; t < 20f; t += Dt)
            {
                crown = Crown(crown, bared: false);
                plug.Step(Dt, bared, crown, WaterTemperature);
            }
            Assert.InRange(FusiblePlug.CoolingWith(210f, 230f, 60f, WaterTemperature, bared, 20f) - plug.CoreTemperature, -0.5f, 0.5f);
        }
        // One that would have melted is left to, and eight hours leave both at the water's temperature.
        Assert.True(FusiblePlug.CoolingWith(225f, 600f, 60f, WaterTemperature, true, 28800f) >= FusiblePlug.MeltingPoint);
        Assert.InRange(FusiblePlug.CoolingWith(225f, 230f, 60f, WaterTemperature, true, 28800f), WaterTemperature - 0.1f, WaterTemperature + 0.1f);
    }

    [Fact]
    public void AMeltedPlugDrownsTheFireWhileTheBoilerHasPressure()
    {
        var plug = new FusiblePlug(WaterTemperature);
        Assert.Equal(0f, plug.Drowning(14f));

        while (!plug.Melted)
            plug.Step(Dt, true, 2000f, WaterTemperature);

        Assert.Equal(1f, plug.Drowning(14f));
        Assert.InRange(plug.Vent(14f), 0.8f, 1.3f);
        Assert.True(plug.Drowning(2.5f) > 0.5f, "the fire cannot be relit to raise steam");
        Assert.True(plug.Drowning(1.5f) < 0.5f);

        plug.Renew(20f);
        Assert.False(plug.Melted);
        Assert.Equal(0f, plug.Vent(14f));
    }

    [Fact]
    public void TheAlarmBlowsWithAnInchInTheGlassAndStopsWhenTheWaterIsBack()
    {
        var alarm = new LowWaterAlarm();
        const float crown = 0.6f;

        Assert.False(alarm.Step(0.8f, crown));
        Assert.True(alarm.Step(crown + LowWaterAlarm.Margin - 0.005f, crown));
        Assert.True(alarm.Step(crown + LowWaterAlarm.Margin + 0.005f, crown));
        Assert.False(alarm.Step(crown + LowWaterAlarm.Margin + 0.02f, crown));
    }

    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(1.01325f, 0f)]
    [InlineData(1.26325f, 0.5f)]
    [InlineData(1.51325f, 1f)]
    [InlineData(15f, 1f)]
    public void AlarmSoundNeedsSteamButTheLowWaterWarningRemains(float pressure, float volume)
    {
        var alarm = new LowWaterAlarm();
        Assert.True(alarm.Step(0f, 0.6f));
        Assert.Equal(volume, LowWaterAlarm.AudibleShare(pressure), 0.00001f);
        Assert.True(alarm.Sounding);
    }
}
