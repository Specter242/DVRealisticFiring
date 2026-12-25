using RealisticStackEffects.Core;

namespace RealisticStackEffects.Core.Tests;

/// <summary>The plume's pass and the firebox's airflow run beside the main thread and are joined in the same frame or the next.</summary>
public class BackgroundWorkTests
{
    private sealed class Counting : BackgroundWork
    {
        public int Input;
        public int Output;
        public int Runs;
        public bool Fails;

        protected override void Run()
        {
            Runs++;
            if (Fails)
                throw new InvalidOperationException("failed");
            Output = Input * 2;
        }
    }

    [Fact]
    public void EachStartRunsOnceWithItsOwnInput()
    {
        // Joined at once, so some run on the pool and some here, and entries
        // the pool comes to late meet later starts.
        var work = new Counting();
        for (var i = 1; i <= 20000; i++)
        {
            work.Input = i;
            work.Start();
            if (i % 3 == 0)
                Thread.SpinWait(200);
            Assert.Null(work.Join());
            Assert.Equal(2 * i, work.Output);
            Assert.Equal(i, work.Runs);
        }
    }

    [Fact]
    public void SeveralAtOnceAllFinish()
    {
        var works = Enumerable.Range(0, 12).Select(_ => new Counting()).ToArray();
        for (var round = 1; round <= 500; round++)
        {
            for (var i = 0; i < works.Length; i++)
            {
                works[i].Input = round * 100 + i;
                works[i].Start();
            }
            foreach (var work in works)
                work.RunIfWaiting();
            for (var i = 0; i < works.Length; i++)
            {
                Assert.Null(works[i].Join());
                Assert.Equal(2 * (round * 100 + i), works[i].Output);
                Assert.Equal(round, works[i].Runs);
            }
        }
    }

    [Fact]
    public void AFailureIsHandedToTheJoinAndForgotten()
    {
        var work = new Counting { Fails = true };
        work.Start();
        Assert.IsType<InvalidOperationException>(work.Join());
        Assert.False(work.Started);
        work.Fails = false;
        work.Input = 4;
        work.Start();
        Assert.Null(work.Join());
        Assert.Equal(8, work.Output);
    }

    [Fact]
    public void JoiningWhatWasNotStartedDoesNothing()
    {
        var work = new Counting();
        Assert.Null(work.Join());
        Assert.Equal(0, work.Runs);
    }

    [Fact]
    public void ItIsReadyOnceFinishedWithoutAJoin()
    {
        var work = new Counting { Input = 3 };
        work.Start();
        Assert.True(SpinWait.SpinUntil(() => work.Ready, 10000));
        Assert.True(work.Started);
        Assert.Null(work.Join());
        Assert.False(work.Ready);
        Assert.Equal(6, work.Output);
    }

    [Fact]
    public void FinishedForALookItIsStillToBeJoined()
    {
        var work = new Counting { Input = 5 };
        work.Finish();
        Assert.Equal(0, work.Runs);
        work.Start();
        work.Finish();
        Assert.Equal(10, work.Output);
        Assert.True(work.Started);
        Assert.Null(work.Join());
        Assert.Equal(1, work.Runs);
    }

    [Fact]
    public void StartingTwiceWithoutAJoinIsRefused()
    {
        var work = new Counting();
        work.Start();
        Assert.Throws<InvalidOperationException>(work.Start);
        Assert.Null(work.Join());
    }
}
