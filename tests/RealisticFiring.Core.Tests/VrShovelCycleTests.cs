namespace RealisticFiring.Core.Tests;

// Replay at the boundary where the game reports grip, load and blade contact.
// The door, scoop, zone selection, coal delivery and rake are production code.
internal sealed class VrShovelReplay
{
    private readonly VrFireDoorPedal pedal = new();
    private readonly AutoFireDoor door = new();
    private readonly VrShovelRake rake = new();
    public readonly FireModel Fire = new(new FireboxParameters(150f, 120f, 0.5f));
    public float Opening { get; private set; } = 0.1f;
    public float Scoop { get; private set; } = 3f;
    public int Strokes { get; private set; }
    public int Rakes { get; private set; }
    public bool Loaded { get; private set; }
    private float payload;

    public void Frame(float time, int trigger = 0, int scroll = 0, bool ui = false,
        bool grip = true, bool load = false, bool contact = false, float across = .5f,
        float depth = .5f, float z = -.3f, float air = AutoFireDoor.AirFull, int other = 0)
    {
        var input = new VrShovelInput();
        input.Include(trigger, grip && trigger != 0, scroll != 0, scroll != 0, pedal.Owner);
        input.Include(other, grip && other != 0, false, false, pedal.Owner);
        var signal = pedal.Step(input, ui, time);
        if (signal.Pressed && door.Press(Opening, time, air))
            Strokes++;
        Opening = door.Step(Opening, signal.Held, time, air) ?? Opening;
        if (grip && trigger != 0 && scroll != 0 && !ui && !signal.Held)
            Scoop = ShovelSize.Wheeled(Scoop, scroll, 1f, 3f);
        if (grip && load && !Loaded)
        {
            Loaded = true;
            payload = Scoop;
        }
        var inside = grip && contact && Opening >= VrShovelRake.DoorOpening;
        var zone = DoorAim.ZoneFor(across, depth);
        if (inside && Loaded)
        {
            Fire.AddCoal(payload, zone);
            Loaded = false;
        }
        if (rake.Step(grip, Loaded, inside, zone, 0, 0, z, time))
        {
            Fire.Rake(zone);
            Rakes++;
        }
    }
}

public class VrShovelCycleTests
{
    [Theory]
    [InlineData(45)]
    [InlineData(90)]
    [InlineData(120)]
    public void SizeOpenDeliverWithdrawRakeAndRestore(int hz)
    {
        foreach (var zone in Enum.GetValues<GrateZone>())
        {
            var replay = new VrShovelReplay();
            var hand = 1 + (int)zone % 2;
            var across = (GrateLayout.Column(zone) + .5f) / 3;
            var depth = (GrateLayout.Row(zone) + .5f) / 3;
            replay.Frame(0, hand, scroll: -1);
            replay.Frame(.2f, hand);
            Assert.Equal(0, replay.Strokes);
            replay.Frame(.3f, load: true);
            for (int i = 0; i < 4 * hz; i++)
            {
                var t = (float)i / hz;
                var contact = t >= 1 && t < 2.2f || t >= 2.6f;
                replay.Frame(.4f + t, hand, scroll: i == hz / 2 ? 1 : 0,
                    contact: contact, across: across, depth: depth, z: contact ? .1f : -.3f);
                if (i == hz)
                {
                    Assert.False(replay.Loaded);
                    Assert.Equal(2.5f, replay.Fire.CoalMass, 4);
                    Assert.Equal(replay.Fire.Zones.Max(s => s.Coal), replay.Fire.Zones[(int)zone].Coal);
                }
                if (t < 2.6f)
                    Assert.Equal(0, replay.Rakes);
            }
            replay.Frame(4.5f);
            replay.Frame(5f);
            Assert.Equal(1, replay.Strokes);
            Assert.Equal(1, replay.Rakes);
            Assert.Equal(2.5f, replay.Scoop);
            Assert.Equal(2.5f, replay.Fire.CoalMass, 4);
            Assert.Equal(.1f, replay.Opening, 4);
        }
    }

    [Fact]
    public void RegrippingAfterDeliveryIsNotASecondEntry()
    {
        var replay = new VrShovelReplay();
        replay.Frame(0, 1, load: true);
        replay.Frame(.15f, 1);
        replay.Frame(.7f, 1, contact: true, z: .1f);
        replay.Frame(1.79f, 1, contact: true, z: .1f);
        replay.Frame(1.8f, grip: false);
        replay.Frame(1.81f, 1, contact: true, z: .1f);
        Assert.Equal(0, replay.Rakes);
        replay.Frame(2, 1);
        replay.Frame(2.5f, 1, contact: true, z: .1f);
        Assert.Equal(1, replay.Rakes);
    }

    [Theory]
    [InlineData(true, 5f)]
    [InlineData(false, 0f)]
    public void BlockedDoorKeepsTheLoad(bool ui, float air)
    {
        var replay = new VrShovelReplay();
        replay.Frame(0, 1, load: true);
        replay.Frame(.2f, 1, ui: ui, air: air);
        replay.Frame(.8f, 1, contact: true);
        Assert.True(replay.Loaded);
        Assert.Equal(0, replay.Strokes);
        Assert.Equal(0f, replay.Fire.CoalMass);
    }

    [Fact]
    public void OtherHeldTriggerCannotInheritAnOpenDoor()
    {
        var replay = new VrShovelReplay();
        replay.Frame(0, 1);
        replay.Frame(.15f, 1);
        replay.Frame(.7f, 1);
        Assert.Equal(1f, replay.Opening);
        replay.Frame(.75f, 2, other: 1);
        Assert.Equal(1f, replay.Opening);
        replay.Frame(.8f, 2);
        replay.Frame(1.5f, 2);
        Assert.Equal(.1f, replay.Opening, 4);
        replay.Frame(1.6f);
        replay.Frame(1.7f, 2);
        replay.Frame(1.9f, 2);
        Assert.Equal(2, replay.Strokes);
    }
}
