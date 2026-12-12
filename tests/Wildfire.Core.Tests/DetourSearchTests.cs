namespace Wildfire.Core.Tests;

public class DetourSearchTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    [InlineData(24)]
    public void NeverCommitsBeforeTheBestReachableBendIsKnown(int limit)
    {
        var search = new DetourSearch(new GroveExtent(32, 16), 262);
        var visited = new HashSet<int>();
        double? Distance(int tile)
        {
            Assert.True(visited.Add(tile));
            return tile switch { 326 => 9, 327 => 9, 261 => 11, _ => null };
        }
        while (!search.Finished)
        {
            Assert.Null(search.Waypoint);
            int before = visited.Count;
            search.Advance(limit, Distance);
            Assert.InRange(visited.Count - before, 1, limit);
        }
        Assert.Equal(326, search.Waypoint);
        Assert.Equal(24, visited.Count);
        search.Advance(limit, Distance);
    }

    [Fact]
    public void ExhaustedSearchDoesNotInventAPath()
    {
        var search = new DetourSearch(new GroveExtent(8, 5), 0);
        search.Advance(6, _ => null);
        Assert.False(search.Finished);
        search.Advance(6, _ => null);
        Assert.True(search.Finished);
        Assert.Null(search.Waypoint);
    }

    [Fact]
    public void InvalidInputIsRejected()
    {
        var search = new DetourSearch(new GroveExtent(8, 5), 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Advance(0, _ => null));
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Advance(1, _ => double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => search.Advance(1, _ => -1));
    }
}
