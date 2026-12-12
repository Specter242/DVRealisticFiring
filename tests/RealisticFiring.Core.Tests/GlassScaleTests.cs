using System;
using Xunit;
using Xunit.Abstractions;

namespace RealisticFiring.Core.Tests;

 public class GlassScaleTests(ITestOutputHelper output)
{
    // The stock S060: its crown sheet and steam outlet, and its glass (session log, 2026-12-11); its water a level of 1.
    private const float Crown = 0.65f, Outlet = 0.95f, Foot = 0.68f, Top = 0.84f, Boiler = 674f / (Outlet - Crown), Aspect = 4.6f / 1.25f;
    private static GlassScale S060 => GlassScale.For(Crown, Outlet, (Foot, Top));

    [Fact]
    public void TheS060sGoalsStandInItsGlass()
    {
        Assert.Equal(0.768f, S060.Level(AutoFiremanBase.GlassGoal), 3);
        Assert.True(S060.Level(AutoFiremanBase.GlassSoak) < Top);
        Assert.Equal(1f, S060.Read(Top), 3);
        Assert.Equal(-0.1875f, S060.Crown, 3);
        // As he read it before: hard work's water and the soak's both over the glass's top.
        var old = GlassScale.For(Crown, Outlet, null);
        Assert.True(old.Level(AutoFiremanBase.GlassBeforeWork) > Top && old.Level(AutoFiremanBase.GlassSoak) > Top);
    }

    [Fact]
    public void TheGlassNeverReachesUnderTheCrownSheetNorOverTheOutlet()
    {
        var wide = GlassScale.For(0.6f, 0.9f, (0.5f, 1f));
        Assert.Equal((0.6f, 0.9f, 0f), (wide.Foot, wide.Top, wide.Crown));
        // A glass that shows next to nothing is a misreading.
        Assert.Equal(0.6f, GlassScale.For(0.6f, 0.9f, (0.7f, 0.72f)).Foot);
        Assert.Equal(1f, GlassScale.For(0.6f, 0.3f, null).Top);
    }

    [Fact]
    public void ACabGlasssRangeIsFoundFromWhatItShows()
    {
        var shown = GlassScale.Shown(l => Math.Clamp((l - Foot) / (Top - Foot), 0f, 1f));
        Assert.Equal(Foot, shown!.Value.Foot, 2);
        Assert.Equal(Top, shown.Value.Top, 2);
        Assert.Null(GlassScale.Shown(_ => 0.5f));
        Assert.Null(GlassScale.Shown(l => 1f - l));
    }

    // An S060's boiler under him on a grade, its glass as the cab shows it, unclamped readings as the game's port gives them.
    private static Footplate Engine(GlassScale scale, float level, FiremanMode mode, float delivery = 3f)
    {
        var engine = new Footplate(mode, injectorDelivery: delivery) { GlassHolds = Boiler * scale.Span, Crown = scale.Crown };
        engine.WaterMass = scale.Read(level) * engine.GlassHolds;
        return engine;
    }

    private static float LevelOf(Footplate engine, GlassScale scale) => scale.Level(engine.Glass);

    private static void Grade(Footplate engine, GlassScale scale, float grade)
    {
        var level = LevelOf(engine, scale);
        engine.Tilt = (BoilerTilt.AtBackhead(level, grade, Aspect) - level) / scale.Span;
    }

    [Theory]
    [InlineData(FiremanMode.Road, 0f)]
    [InlineData(FiremanMode.Road, 0.02f)]
    [InlineData(FiremanMode.Road, 0.04f)]
    [InlineData(FiremanMode.Shunting, 0f)]
    [InlineData(FiremanMode.Shunting, 0.02f)]
    [InlineData(FiremanMode.Shunting, 0.04f)]
    [InlineData(FiremanMode.Shunting, -0.03f)]
    public void HeNeverFeedsAFullGlassOnAnyGrade(FiremanMode mode, float grade)
    {
        var scale = S060;
        var engine = Engine(scale, 0.74f, mode);
        engine.WorkAhead = 0.8f;
        float highest = 0f, lowest = 1f, fedFull = 0f;
        for (var t = 0f; t < 1800f; t += 1f)
        {
            // Pull, drift, and stand by turns.
            engine.EngineSteam = t % 300f < 120f ? 2f : 0f;
            engine.Standing = t % 300f > 240f;
            Grade(engine, scale, grade);
            engine.Run(1f);
            var shown = engine.GlassShown;
            highest = Math.Max(highest, shown);
            lowest = Math.Min(lowest, LevelOf(engine, scale) + engine.Tilt * scale.Span);
            if (shown >= 1f && engine.Last.Injector > 0f)
                fedFull += 1f;
        }
        output.WriteLine($"{mode}, {grade:P0}: glass at most {highest:P0}, water at the backhead at least {lowest:F3} (crown sheet {Crown}); fed full {fedFull:F0} s");
        Assert.True(fedFull == 0f && highest < 1f);
        Assert.True(lowest > Crown);
    }

    [Fact]
    public void OnTheOldScaleHeFedTheFullGlass()
    {
        var old = GlassScale.For(Crown, Outlet, null);
        var engine = Engine(old, 0.74f, FiremanMode.Road);
        engine.WorkAhead = 0.8f;
        var fedFull = 0f;
        engine.Run(1800f, e => fedFull += LevelOf(e, old) >= Top && e.Last.Injector > 0f ? Footplate.Dt : 0f);
        output.WriteLine($"fed {fedFull:F0} s with the glass full");
        Assert.True(fedFull > 30f);
    }

    [Fact]
    public void AGlassAlreadyFullHeShutsTheFeedAtOnce()
    {
        var scale = S060;
        var engine = Engine(scale, 0.72f, FiremanMode.Road);
        engine.EngineSteam = 1f;
        for (var t = 0f; t < 600f && engine.Last.Injector <= 0f; t += 1f)
            engine.Run(1f);
        Assert.True(engine.Last.Injector > 0f);
        // Onto a steep climb: the glass fills with no water added.
        engine.Tilt = 1.2f - engine.Glass;
        engine.Run(8f);
        Assert.Equal(0f, engine.Last.Injector);
    }

    [Fact]
    public void ADescentAheadNeverFillsTheGlassOnTheClimbToIt()
    {
        // The cause the audit found: the water wanted for the descent overrode the glass's top on the climb.
        var scale = S060;
        var engine = Engine(scale, 0.74f, FiremanMode.Road);
        engine.EngineSteam = 1.5f;
        engine.Tilt = engine.TiltHigh = 0.5f;
        engine.TiltLow = -0.5f;
        var highest = 0f;
        engine.Run(900f, e => highest = Math.Max(highest, e.GlassShown));
        output.WriteLine($"climbing, a like descent ahead: glass at most {highest:P0}, holding {engine.Fireman.GlassTarget:P0}");
        Assert.True(highest < 1f);
        // Over the top, the descent comes: he fills for it, the crown sheet covered.
        engine.Tilt = engine.TiltHigh = 0f;
        engine.Run(120f);
        engine.Tilt = -0.5f;
        var lowest = 1f;
        engine.Run(600f, e => lowest = Math.Min(lowest, e.GlassShown));
        output.WriteLine($"on the descent: glass at least {lowest:P0}, the crown sheet at {scale.Crown:P0}");
        Assert.True(lowest > scale.Crown);
    }
}
