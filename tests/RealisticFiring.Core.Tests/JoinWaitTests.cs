namespace RealisticFiring.Core.Tests;

public class JoinWaitTests
{
    // Serviced every 20 ms from a start, as the frames do; the times of the hellos sent.
    private static List<double> Run(JoinWait wait, double from, double seconds)
    {
        var sent = new List<double>();
        for (var i = 0; i * 0.02 <= seconds; i++)
        {
            var now = from + i * 0.02;
            wait.Advance(now);
            if (wait.TakeHello())
                sent.Add(now - from);
        }
        return sent;
    }

    [Fact] public void AHelloGoesAtOnceAndEveryThreeSecondsTenTimesAtMost()
    {
        var wait = new JoinWait();
        wait.Begin(1000.0);
        var sent = Run(wait, 1000.0, 60.0);
        Assert.Equal(JoinWait.MostHellos, sent.Count);
        for (var i = 0; i < sent.Count; i++)
            Assert.InRange(sent[i], i * JoinWait.HelloEvery - 1e-6, i * JoinWait.HelloEvery + 0.03 * (i + 1));
        Assert.False(wait.Active);
    }

    [Fact] public void TheWaitIsOverAfterThirtySecondsAndNotBefore()
    {
        var wait = new JoinWait();
        wait.Begin(50.0);
        wait.Wait();
        Run(wait, 50.0, 29.9);
        Assert.False(wait.Overdue);
        Run(wait, 79.9, 0.2);
        Assert.True(wait.Overdue);
        wait.StopWaiting();
        Assert.False(wait.Overdue);
    }

    [Fact] public void TwoCallersOnOneClockSendEachHelloOnce()
    {
        var wait = new JoinWait();
        wait.Begin(0.0);
        var sent = 0;
        for (var now = 0.0; now < 10.0; now += 0.01)
            for (var caller = 0; caller < 2; caller++)
            {
                wait.Advance(now);
                if (wait.TakeHello())
                    sent++;
            }
        Assert.Equal(4, sent);
    }

    [Fact] public void AFrameLongerThanTheWaitDoesNotEndIt()
    {
        var wait = new JoinWait();
        wait.Begin(0.0);
        wait.Wait();
        wait.Advance(45.0);
        Assert.False(wait.Overdue);
        wait.StopWaiting();
        wait.StopHellos();
        Assert.False(wait.Active);
    }

    [Fact] public void AClockThatStandsOrGoesBackCountsNothing()
    {
        var wait = new JoinWait();
        wait.Begin(100.0);
        wait.Wait();
        for (var i = 0; i < 100; i++)
        {
            wait.Advance(100.0);
            wait.Advance(90.0);
            wait.Advance(double.NaN);
        }
        Assert.False(wait.Overdue);
        Assert.True(wait.TakeHello());
        Assert.False(wait.TakeHello());
    }

    [Fact] public void ASessionJoinedAgainStartsAfresh()
    {
        var wait = new JoinWait();
        wait.Begin(0.0);
        wait.Wait();
        Run(wait, 0.0, 40.0);
        Assert.True(wait.Overdue);
        wait.Begin(500.0);
        Assert.False(wait.Waiting);
        wait.Wait();
        Assert.False(wait.Overdue);
        Assert.Single(Run(wait, 500.0, 2.9));
    }
}
