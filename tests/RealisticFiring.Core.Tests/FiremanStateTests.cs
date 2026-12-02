using System.Reflection;
using RealisticFiring.Core;

namespace RealisticFiring.Core.Tests;

/// <summary>What a multiplayer guest's fireman shows of the host's (AUDIT-3, 2026-12-02).</summary>
public class FiremanStateTests
{
    // Every field with a figure of its own, within its bounds.
    private static FiremanState Full(bool oil) => new FiremanState
    {
        CallLeft = 42f, PressureTarget = 13.5f, PlannedSteam = 3.2f, GlassTarget = 0.61f, Trim = 1.45f,
        OnPump = true, BlowingDown = true, BlowingGlass = true, Oil = oil,
        CoalTarget = oil ? 0f : 310f, SmokeTrim = oil ? 0f : 0.2f, RoundLeft = oil ? 0 : 4, Raking = !oil, Stoking = !oil,
        WaitingOnSmoke = !oil, EasingOnSmoke = !oil, SmokeLimited = !oil, DriftDraft = !oil,
        Valve = oil ? 0.55f : 0f, LeastFire = oil ? 0.07f : 0f, StackBlack = oil, StackClear = oil,
        SafetyValve = 15f, Solids = 2300f, Injector = InjectorState.Working, Pump = FeedPumpState.Racing,
        HasStoker = true, StokerJammed = true, StokerTableLoaded = true,
        StokerThrottle = 0.11f, LeftFrontJet = 0.12f, RightFrontJet = 0.13f, LeftBackJet = 0.14f, RightBackJet = 0.15f,
        Atomizer = 0.16f, Heater = 0.17f,
        Notices = (int)(FiremanNotice.LowWater | FiremanNotice.HotOil),
    };

    private static AutoFiremanBase Guest(bool oil) => oil ? new AutoOilFireman() : (AutoFiremanBase)new AutoFireman();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryFieldShownComesBackAsSent(bool oil)
    {
        var sent = Full(oil);
        Assert.True(sent.Valid);
        var guest = Guest(oil);
        guest.Mode = FiremanMode.Road;
        guest.Call = FiremanCall.HeavyAhead;
        Assert.True(guest.Mirror(sent));
        Assert.Equal(sent, guest.Snapshot());

        // Each field of the state is one of the fireman's own, not left at what it was.
        Assert.True(guest.Mirror(new FiremanState { Oil = oil }));
        Assert.Equal(new FiremanState { Oil = oil }, guest.Snapshot());
    }

    [Fact]
    public void AWorkingCoalFiremansDecisionsReachAGuest()
    {
        var fire = FireTestKit.BurningFire(Footplate.S282, 40f);
        var host = new AutoFireman { Mode = FiremanMode.Road, Call = FiremanCall.HeavyAhead };
        var r = new FiremanReadings
        {
            Pressure = 12f, SafetyValve = 15f, Work = 0.5f, FullWorkSteam = 5f, Glass = 0.5f, GlassMass = 3000f,
            TenderWater = 10000f, TenderCoal = 10000f, ShovelMass = 3f, Solids = 2300f, InjectorFullFeed = 5f, Throttle = 0.6f,
        };
        for (var i = 0; i < 300; i++)
            host.Worked(r, host.Step(0.1f, fire, r));
        var guest = new AutoFireman { Mode = host.Mode, Call = host.Call };
        Assert.True(guest.Mirror(host.Snapshot()));
        Assert.Equal(host.PressureTarget, guest.PressureTarget);
        Assert.Equal(host.PlannedSteam, guest.PlannedSteam);
        Assert.Equal(host.CoalTarget, guest.CoalTarget);
        Assert.Equal(host.GlassTarget, guest.GlassTarget);
        Assert.Equal(host.CallLeft, guest.CallLeft, 3);
        Assert.True(guest.CallLeft < AutoFiremanBase.CallTime - 25f && guest.CoalTarget > 0f);
        Assert.Equal(host.BlowingDown, guest.BlowingDown);
        Assert.True(guest.BlowingDown);
    }

    [Fact]
    public void ACallsTimeLeftIsNoneWithoutACall()
    {
        var guest = new AutoFireman();
        Assert.True(guest.Mirror(new FiremanState { CallLeft = 90f }));
        Assert.Equal(0f, guest.CallLeft);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrderedOffHereNothingOfTheHostsIsHeardUntilItsNextWord(bool oil)
    {
        var guest = oil ? new AutoOilFireman() : (AutoFiremanBase)new AutoFireman();
        guest.Mode = FiremanMode.Road;
        Assert.True(guest.Mirror(Full(oil)));
        Assert.True(guest.HostHeard);
        // Another order than Off is of the same fireman at work.
        guest.Mode = FiremanMode.Shunting;
        Assert.True(guest.HostHeard);
        guest.Mode = FiremanMode.Off;
        Assert.False(guest.HostHeard);
        guest.Mode = FiremanMode.Road;
        Assert.False(guest.HostHeard);
        Assert.True(guest.Mirror(Full(oil)));
        Assert.True(guest.HostHeard);
    }

    [Fact]
    public void TheOtherKindsFireIsNotShown()
    {
        var coal = new AutoFireman();
        Assert.True(coal.Mirror(Full(oil: true)));
        Assert.Equal((13.5f, 0f), (coal.PressureTarget, coal.CoalTarget));
        var oil = new AutoOilFireman();
        Assert.True(oil.Mirror(Full(oil: false)));
        Assert.Equal((13.5f, 0f, AutoOilFireman.LeastFireColdBrick), (oil.PressureTarget, oil.Valve, oil.LeastFire));
    }

    public static IEnumerable<object[]> Figures() => typeof(FiremanState)
        .GetFields(BindingFlags.Public | BindingFlags.Instance)
        .Where(f => f.FieldType != typeof(bool))
        .Select(f => new object[] { f.Name });

    [Theory]
    [MemberData(nameof(Figures))]
    public void AFigureThatIsNoneOrOutOfBoundsChangesNothingAndIsNeverSent(string name)
    {
        var field = typeof(FiremanState).GetField(name)!;
        var bad = field.FieldType == typeof(float) ? new object[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 1e9f, -1e9f }
            : field.FieldType == typeof(int) ? new object[] { -1, int.MaxValue, int.MinValue }
            : new[] { Enum.ToObject(field.FieldType, 200), Enum.ToObject(field.FieldType, -1) };
        foreach (var value in bad)
        {
            object boxed = Full(oil: false);
            field.SetValue(boxed, value);
            var damaged = (FiremanState)boxed;
            Assert.False(damaged.Valid, $"{name} = {value}");
            var guest = new AutoFireman { Mode = FiremanMode.Road, Call = FiremanCall.EasingOff };
            var before = guest.Snapshot();
            Assert.False(guest.Mirror(damaged));
            Assert.Equal(before, guest.Snapshot());
        }
    }

    [Fact]
    public void AHostsWildReadingsAreSentWithinBounds()
    {
        var host = new AutoFireman();
        host.Worked(new FiremanReadings { SafetyValve = float.NaN, Solids = float.PositiveInfinity },
            new FiremanActions { StokerThrottle = float.NaN, Heater = -3f, Atomizer = 7f, Notices = (FiremanNotice)(-1) });
        var sent = host.Snapshot();
        Assert.True(sent.Valid);
        Assert.Equal((0f, FiremanState.MostSolids, 0f, 0f, 1f), (sent.SafetyValve, sent.Solids, sent.StokerThrottle, sent.Heater, sent.Atomizer));
    }

    [Fact]
    public void EveryNoticeIsCarried()
    {
        foreach (FiremanNotice notice in Enum.GetValues(typeof(FiremanNotice)))
            Assert.True(new FiremanState { Notices = (int)notice }.Valid, notice.ToString());
    }
}
