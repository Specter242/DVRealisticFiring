namespace RealisticFiring.Core.Tests;

public class VrFireIronTests
{
    private static VrFireIron Start(GrateZone zone = GrateZone.Center, int hand = 1)
    {
        var iron = new VrFireIron();
        Assert.Null(iron.Step(0, 7, zone, 0, 0, 0));
        Assert.Null(iron.Step(hand, 7, zone, 0, 0, 0));
        Assert.Equal(zone, iron.Selected);
        return iron;
    }

    [Theory]
    [InlineData(0, 1, 0, null)]
    [InlineData(-1, 0, 0, GrateDirection.Left)]
    [InlineData(1, 0, 0, GrateDirection.Right)]
    [InlineData(0, 0, 1, GrateDirection.Front)]
    [InlineData(0, 0, -1, GrateDirection.Back)]
    public void OneStrokeFromOriginalZoneAtAnyCadence(float x, float y, float z, GrateDirection? expected)
    {
        foreach (var hz in new[] { 45, 90, 120 })
        foreach (var hand in new[] { 1, 2 })
        {
            var iron = Start(GrateZone.MidLeft, hand);
            var count = 0;
            for (int i = 0; i < hz * 2; i++)
            {
                var travel = .16f * MathF.Sin(MathF.PI * i / hz);
                var action = iron.Step(hand, 7, GrateZone.Center, x * travel, y * travel, z * travel);
                if (action is not { } stroke)
                    continue;
                Assert.Equal(GrateZone.MidLeft, stroke.Zone);
                Assert.Equal(expected, stroke.Direction);
                count++;
            }
            Assert.Equal(1, count);
        }
    }

    [Fact]
    public void SliceThenHookOutKeepsCoalAndTakesOnlyLooseMaterial()
    {
        var fire = FireTestKit.BurningFire(new FireboxParameters(150f, 120f, .5f), 45f);
        var zone = fire.Zones[(int)GrateZone.UnderDoor];
        zone.Clinker = 3f;
        var coal = zone.Coal;
        var iron = Start(GrateZone.UnderDoor);
        var lift = iron.Step(1, 7, GrateZone.Center, 0, .11f, 0)!.Value;
        Assert.Null(lift.Direction);
        fire.Slice(lift.Zone);
        Assert.InRange(zone.Clinker, .1f, 2.9f);
        var loose = zone.Ash;
        iron.Step(0, 7, GrateZone.UnderDoor, 0, 0, 0);
        iron.Step(2, 7, GrateZone.UnderDoor, 0, 0, 0);
        var pull = iron.Step(2, 7, GrateZone.UnderDoor, 0, 0, -.12f)!.Value;
        fire.Push(pull.Zone, pull.Direction!.Value);
        Assert.True(fire.HookedOut > 0);
        Assert.Equal(loose, zone.Ash + fire.HookedOut, 4);
        Assert.Equal(coal, zone.Coal);
    }

    [Fact]
    public void JitterDiagonalsAndLoweringDoNotWorkTheFire()
    {
        var iron = Start();
        for (var i = 0; i < 500; i++)
            Assert.Null(iron.Step(1, 7, GrateZone.Center, .009f * (i % 2), .01f, -.01f));
        Assert.Null(iron.Step(1, 7, GrateZone.Center, .15f, 0, .15f));
        Assert.Null(iron.Step(1, 7, GrateZone.Center, 0, -.2f, 0));
        Assert.Null(iron.Step(0, 7, GrateZone.Center, 0, 0, -.3f));
    }

    [Theory]
    [InlineData(2, 7, true)]
    [InlineData(1, 8, true)]
    [InlineData(1, 7, false)]
    public void LosingHandEngineOrAimRequiresRelease(int hand, int engine, bool valid)
    {
        var iron = Start();
        Assert.Null(iron.Step(hand, engine, valid ? GrateZone.Center : null, .15f, 0, 0));
        Assert.Null(iron.Step(1, 7, GrateZone.Center, 0, .15f, 0));
        Assert.Null(iron.Selected);
        iron.Step(0, 7, GrateZone.Center, 0, 0, 0);
        iron.Step(1, 7, GrateZone.Center, 0, 0, 0);
        iron.Cancel();
        Assert.Null(iron.Step(1, 7, GrateZone.Center, .15f, 0, 0));
        Assert.Null(iron.Step(1, 7, GrateZone.Center, -.15f, 0, 0));
    }
}
