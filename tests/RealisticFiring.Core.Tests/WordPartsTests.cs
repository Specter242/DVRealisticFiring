namespace RealisticFiring.Core.Tests;

public class WordPartsTests
{
    [Fact] public void AWordOfOnePartIsWholeAtOnce()
    {
        var parts = new WordParts<string>();
        Assert.Equal(new[] { "a" }, parts.Take(1, 0, 1, "a"));
        Assert.False(parts.Waiting);
    }

    [Fact] public void AWordIsGivenOutOnceAllItsPartsAreHereInOrderHoweverTheyLand()
    {
        var parts = new WordParts<string>();
        Assert.Null(parts.Take(7, 2, 3, "c"));
        Assert.Null(parts.Take(7, 0, 3, "a"));
        Assert.Null(parts.Take(7, 0, 3, "again"));
        Assert.True(parts.Waiting);
        Assert.Equal(new[] { "a", "b", "c" }, parts.Take(7, 1, 3, "b"));
        Assert.False(parts.Waiting);
    }

    [Fact] public void ANewerWordDropsAnOlderOneStillShortAndAnOlderPartIsNoneOfIt()
    {
        var parts = new WordParts<string>();
        Assert.Null(parts.Take(ushort.MaxValue, 0, 2, "old"));
        // The count wraps.
        Assert.Null(parts.Take(0, 1, 2, "b"));
        Assert.Null(parts.Take(ushort.MaxValue, 1, 2, "old"));
        Assert.Equal(new[] { "a", "b" }, parts.Take(0, 0, 2, "a"));

        Assert.Null(parts.Take(1, 0, 2, "old"));
        Assert.Equal(new[] { "whole" }, parts.Take(2, 0, 1, "whole"));
        Assert.False(parts.Waiting);
    }

    [Fact] public void APartThatIsNoneIsNotTaken()
    {
        var parts = new WordParts<string>();
        Assert.Null(parts.Take(1, 0, 0, "x"));
        Assert.Null(parts.Take(1, -1, 2, "x"));
        Assert.Null(parts.Take(1, 2, 2, "x"));
        Assert.False(parts.Waiting);
        Assert.Null(parts.Take(1, 0, 2, "a"));
        // Of another number of parts than the word has.
        Assert.Null(parts.Take(1, 1, 3, "x"));
        Assert.Equal(new[] { "a", "b" }, parts.Take(1, 1, 2, "b"));
    }

    [Fact] public void ClearedItWaitsForNothing()
    {
        var parts = new WordParts<string>();
        parts.Take(1, 0, 2, "a");
        parts.Clear();
        Assert.False(parts.Waiting);
        Assert.Null(parts.Take(1, 1, 2, "b"));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(512, 1)]
    [InlineData(513, 2)]
    [InlineData(1024, 2)]
    [InlineData(1200, 3)]
    public void EveryItemIsInOnePart(int count, int needed)
    {
        var items = Enumerable.Range(0, count).ToArray();
        Assert.Equal(needed, WordParts<int>.Needed(count, 512));
        var slices = Enumerable.Range(0, needed).Select(i => WordParts<int>.Slice(items, i, 512)).ToList();
        Assert.All(slices, s => Assert.InRange(s.Length, 0, 512));
        Assert.Equal(items, slices.SelectMany(s => s));
        Assert.Empty(WordParts<int>.Slice(items, needed, 512));
        Assert.Empty(WordParts<int>.Slice(null!, 0, 512));
    }
}
