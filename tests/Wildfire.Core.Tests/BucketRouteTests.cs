namespace Wildfire.Core.Tests;

public class BucketRouteTests
{
    [Fact]
    public void ArrivalAccountsForLoadedSpeedBeforeTheWalkHome()
    {
        var first = new BucketRoute(1, 6, 1);
        var earlier = new BucketRoute(6, 3, 12);
        Assert.True(first.FasterThan(null));
        Assert.True(earlier.FasterThan(first));
        Assert.False(first.FasterThan(earlier));
        Assert.True(new BucketRoute(4, 4, 11).FasterThan(earlier));
        Assert.False(new BucketRoute(4, 4, 12).FasterThan(earlier));
    }

    [Fact]
    public void InvalidLegsCannotWin()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BucketRoute(-1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BucketRoute(0, double.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BucketRoute(0, 1, double.PositiveInfinity));
    }

    [Theory]
    [InlineData(40.5, 3.5, 40.5, 3.5, true)]
    [InlineData(40.5, 4.5, 40.5, 4.5, false)]
    [InlineData(41.5, 3.5, 22, 3.5, true)]
    [InlineData(40, 5, 40, 1, true)]
    [InlineData(39, 4, 41, 2, true)]
    [InlineData(39, 3.99, 41, 1.99, false)]
    [InlineData(39, 4.01, 41, 2.01, true)]
    [InlineData(40.5, 4.5, 39.5, 6.5, false)]
    public void EntireSegmentMustClearTheFlame(double x, double y, double endX, double endY, bool crosses)
    {
        var fire = new BurningColumn(40, 3);
        Assert.Equal(crosses, fire.Crosses(x, y, endX, endY));
        Assert.Equal(crosses, fire.Crosses(endX, endY, x, y));
    }

    [Fact]
    public void PickTheFirstObstructionInTheDirectionOfTravel()
    {
        var tile = new BurningColumn(2, 5);
        Assert.Equal(.25, tile.Entry(0, 5.5, 8, 5.5));
        Assert.Equal(.625, tile.Entry(8, 5.5, 0, 5.5));
        Assert.Equal(0, tile.Entry(2.5, 5.5, 2.5, 5.5));
        Assert.Null(tile.Entry(0, 4, 8, 4));
    }

    [Fact]
    public void DetourRingsAreBoundedAndNeverWrapAtTheForestEdge()
    {
        var patch = new GroveExtent(8, 5);
        var points = GroveDetour.Candidates(patch, 19).ToArray();
        Assert.Equal(24, points.Distinct().Count());
        Assert.DoesNotContain(19, points);
        Assert.Equal(new[] {10,11,12,18,20,26,27,28}, points.Take(8));
        Assert.Equal(new[] {1,8,9,2,10,16,17,18}, GroveDetour.Candidates(patch, 0));
        Assert.Equal(new[] {30,31,38,21,22,23,29,37}, GroveDetour.Candidates(patch, 39));
        Assert.Throws<ArgumentOutOfRangeException>(() => GroveDetour.Candidates(patch, 40).ToArray());
    }
}
