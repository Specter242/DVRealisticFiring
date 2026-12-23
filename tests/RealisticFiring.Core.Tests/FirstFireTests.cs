using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>The new player's two notices: short, one step at a time, and true in VR, where the overlay and its keys are not seen.</summary>
public class FirstFireTests
{
    private const string Step = "The fire's out: shovel in some coal and light it with the lighter at the open fire door.";

    [Fact]
    public void AColdEngineIsToldHowToLightItAndThatTheFiremanComesAfter()
    {
        var text = FirstFire.First(false, Step, FirstFire.Overlay("F6", false, false), FirstFire.Orders("F7", false, false));
        Assert.Contains(Step, text);
        Assert.Contains("(F6)", text);
        Assert.Contains("Once the fire is lit, the fireman can fire and feed", text);
        Assert.DoesNotContain("F8", text);
    }

    [Fact]
    public void ALitEngineIsSentToTheOverlayAndTheFireman()
    {
        var text = FirstFire.First(true, null, FirstFire.Overlay("F6", false, false), FirstFire.Orders("F7", false, false));
        Assert.Contains("the fire is lit", text);
        Assert.Contains("F6", text);
        Assert.Contains("F7", text);
    }

    [Theory]
    [InlineData(true, false, "firing tablet")]
    [InlineData(true, true, "Comms Tablet")]
    public void InVrTheTabletIsNamedAndNoKey(bool vr, bool merged, string where)
    {
        var overlay = FirstFire.Overlay("F6", vr, merged);
        var orders = FirstFire.Orders("F7", vr, merged);
        foreach (var text in new[] { FirstFire.First(false, Step, overlay, orders), FirstFire.First(true, null, overlay, orders), FirstFire.Caught(orders) })
            Assert.DoesNotMatch("F[0-9]", text);
        Assert.Contains(where, overlay);
        Assert.Contains(where, orders);
    }

    [Fact]
    public void AnUnboundKeyIsNotNamed() =>
        Assert.Contains("firing tablet", FirstFire.Caught(FirstFire.Orders(null, false, false)));

    [Fact]
    public void AFireHasCaughtOnceItsCoalBurns()
    {
        var parameters = new FireboxParameters(150f, 120f, 0.5f);
        Assert.False(FiringAdvice.Caught(new FireModel(parameters)));
        Assert.False(FiringAdvice.Caught(FireTestKit.BurningFire(parameters, 0.2f)));
        Assert.True(FiringAdvice.Caught(FireTestKit.BurningFire(parameters, 5f)));
    }
}
