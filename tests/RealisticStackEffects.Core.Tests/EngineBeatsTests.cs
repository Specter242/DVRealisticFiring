using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

/// <summary>
/// TrainGuy (Discord, 2026-12): Rearranged S282's articulated engines smoked
/// only by "the drivers attached to the boiler" (#321).
/// </summary>
public class EngineBeatsTests
{
    private static int Run(EngineBeats engine, float turns, float pressure, bool toStack)
    {
        var beats = 0;
        engine.Read(0f, pressure, toStack);
        for (var i = 1; i <= 100; i++)
        {
            engine.Read(i * turns / 100f % 1f, pressure, toStack);
            if (engine.Blowing)
                beats += engine.Crossed;
        }
        return beats;
    }

    [Fact]
    public void ASlippingEngineBeatsByItsOwnCrank()
    {
        Assert.Equal(4, Run(new EngineBeats(4), 1f, 4f, true));
        Assert.Equal(12, Run(new EngineBeats(4), 3f, 4f, true));
    }

    [Fact]
    public void AnEngineNotExhaustingToTheStackIsSilentThere()
    {
        Assert.Equal(0, Run(new EngineBeats(4), 3f, 6f, false));
    }

    [Fact]
    public void JoiningInMakesNoFalseBeat()
    {
        var engine = new EngineBeats(4);
        engine.Read(0.1f, 4f, false);
        engine.Read(0.9f, 4f, false);
        engine.Read(0.95f, 4f, true);

        Assert.True(engine.Blowing);
        Assert.Equal(0, engine.Crossed);
    }

    [Fact]
    public void OneEngineIsAsBefore()
    {
        var engine = new EngineBeats(4);
        engine.Read(0f, 0.8f, true);
        engine.Read(0.1f, 0.8f, true);

        Assert.Equal(0.8f, EngineBeats.HardestPressure(new[] { engine }));
        Assert.Equal(0f, EngineBeats.PerSecond(new[] { engine }, 0.1f));
        engine.Read(0.2f, 4f, true);
        Assert.Equal(4f, EngineBeats.HardestPressure(new[] { engine }));
        Assert.Equal(4f, EngineBeats.PerSecond(new[] { engine }, 0.1f), 3);
    }

    [Fact]
    public void TheStackTakesEveryEnginesBeats()
    {
        var front = new EngineBeats(4);
        var rear = new EngineBeats(4);
        var receiver = new EngineBeats(4);
        front.Read(0f, 2f, true);
        rear.Read(0f, 5f, true);
        receiver.Read(0f, 9f, false);
        front.Read(0.1f, 2f, true);
        rear.Read(0.3f, 5f, true);
        receiver.Read(0.3f, 9f, false);
        var all = new[] { front, rear, receiver };

        Assert.Equal(5f, EngineBeats.HardestPressure(all));
        Assert.Equal(16f, EngineBeats.PerSecond(all, 0.1f), 3);
    }
}
