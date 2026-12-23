namespace RealisticFiring.Core.Tests;

 public class CallWatchTests
{
    private const float Whole = AutoFiremanBase.CallTime;
    private readonly object engine = new object(), other = new object();
    private readonly CallWatch watch = new CallWatch();

    private FiremanCall Look(FiremanCall call, double now, float left = Whole) => watch.Look(engine, call, call == FiremanCall.None ? 0f : left, now);

    [Fact]
    public void AnothersCallIsToldOnce()
    {
        Assert.Equal(FiremanCall.None, Look(FiremanCall.None, 0));
        Assert.Equal(FiremanCall.HeavyAhead, Look(FiremanCall.HeavyAhead, 1));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 2));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.None, 10));
        Assert.Equal(FiremanCall.EasingOff, Look(FiremanCall.EasingOff, 20));
    }

    [Fact]
    public void OneStandingAsThePlayerComesAboardIsNot()
    {
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 0));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 1));
        Assert.Equal(FiremanCall.None, watch.Look(other, FiremanCall.EasingOff, Whole, 2));
        Assert.Equal(FiremanCall.None, watch.Look(null, FiremanCall.None, 0f, 3));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.EasingOff, 4));
    }

    [Fact]
    public void AStaleOneIsNot()
    {
        // The host's first word after joining: a call made a minute ago.
        Look(FiremanCall.None, 0);
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 1, Whole - 60f));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.EasingOff, 2, float.NaN));
    }

    [Fact]
    public void ThePlayersOwnIsNotNorWhatTheMirrorStillShows()
    {
        Look(FiremanCall.None, 0);
        watch.MadeHere(engine, FiremanCall.None, FiremanCall.HeavyAhead, 1);
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 1.1));
        // A mirror from before the host had it, and then with it.
        Assert.Equal(FiremanCall.None, Look(FiremanCall.None, 1.2));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 1.5));
        // Changed to the other: the old one shows a moment more.
        watch.MadeHere(engine, FiremanCall.HeavyAhead, FiremanCall.EasingOff, 3);
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 3.1));
        Assert.Equal(FiremanCall.None, Look(FiremanCall.EasingOff, 3.4));
        // Later, the same call by somebody else is told.
        Assert.Equal(FiremanCall.None, Look(FiremanCall.None, 20));
        Assert.Equal(FiremanCall.EasingOff, Look(FiremanCall.EasingOff, 21));
    }

    [Fact]
    public void ManyInARowAreToldAsTheLastOneStanding()
    {
        Look(FiremanCall.None, 0);
        Assert.Equal(FiremanCall.HeavyAhead, Look(FiremanCall.HeavyAhead, 1));
        var told = 0;
        for (var i = 0; i < 10; i++)
            if (Look(i % 2 == 0 ? FiremanCall.EasingOff : FiremanCall.HeavyAhead, 1.2 + i * 0.2) != FiremanCall.None)
                told++;
        Assert.Equal(0, told);
        Assert.Equal(FiremanCall.HeavyAhead, Look(FiremanCall.HeavyAhead, 1 + CallWatch.LeastInterval));
        // One taken back while it waited is not told.
        Look(FiremanCall.EasingOff, 6);
        Look(FiremanCall.None, 7);
        Assert.Equal(FiremanCall.None, Look(FiremanCall.None, 12));
    }

    [Fact]
    public void OutOfASessionItForgets()
    {
        Look(FiremanCall.None, 0);
        watch.Clear();
        Assert.Equal(FiremanCall.None, Look(FiremanCall.HeavyAhead, 1));
    }

    [Fact]
    public void ACallMadeWithHimOffLapsesAsOneToHimDoes()
    {
        var man = new AutoFireman { Mode = FiremanMode.Off, Call = FiremanCall.HeavyAhead };
        for (var i = 0; i < 1700; i++)
            man.StandBy(0.1f);
        Assert.Equal(FiremanCall.HeavyAhead, man.Call);
        Assert.InRange(man.CallLeft, 9f, 11f);
        for (var i = 0; i < 110; i++)
            man.StandBy(0.1f);
        Assert.Equal(FiremanCall.None, man.Call);
        // On duty he ages it himself.
        man.Mode = FiremanMode.Road;
        man.Call = FiremanCall.EasingOff;
        man.StandBy(1000f);
        Assert.Equal(FiremanCall.EasingOff, man.Call);
    }
}
