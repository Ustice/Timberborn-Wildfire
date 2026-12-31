namespace Wildfire.Timberborn.Tests;

public sealed partial class WardenElevatedTargetTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ADirectWalkToTheClosestThrowingStopNeedsNoHigherDeckSearch(int height)
    {
        var f = new Fixture(height, depth: 32);
        Assert.True(f.Find(out var target));
        var stop = target!.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(1, f.Coordinate(stop, "y"));
        Assert.Equal(1, f.PathQueries);
        Assert.Equal(1, f.MeshQueries);
        Assert.Equal(0, f.TerrainQueries);
    }

    [Theory]
    [InlineData(null, true, 9)]
    [InlineData(5, false, 4)]
    public void AHighWardenChecksEveryFloorDownToTheFire(int? roof, bool open, int levels)
    {
        var f = new Fixture(1, deck: 10, depth: 32, roof: roof);
        Assert.Equal(open, f.Find(out _, startHeight: 10));
        Assert.Equal(levels, f.TerrainQueries);
        Assert.Equal(open ? 1 : 0, f.PathQueries);
    }

    [Theory]
    [InlineData(1, 1.5f, 1)]
    [InlineData(2, 1.5f, 2)]
    [InlineData(1, 1.501f, 2)]
    [InlineData(2, 1.499f, 1)]
    public void BetweenDecksOnlyAnExactTieFavorsTheFireFloor(int height, float start, int expected)
    {
        var f = new Fixture(height, deck: 1) { OtherDeck = 2 };
        Assert.True(f.Find(out var target, startHeight: start));
        var stop = target!.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(expected, f.Coordinate(stop, "y"));
        Assert.Equal(1, f.PathQueries);
    }

    [Fact]
    public void AShortLoadedWalkNeedsNoRoofChecksForUncompetitiveStops()
    {
        var redirect = new Fixture(1, depth: 32);
        Assert.True(redirect.Redirect(out _, shoreZ: 2.25f));
        Assert.Equal(0, redirect.TerrainQueries);

        var alternate = new Fixture(1, depth: 32);
        Assert.NotNull(alternate.Reroute());
        Assert.Equal(0, alternate.TerrainQueries);
    }

    [Theory]
    [InlineData(null, true, 9)]
    [InlineData(5, false, 4)]
    public void AHighVolunteerStillChecksInterveningFloors(int? roof, bool open, int levels)
    {
        var f = new Fixture(1, depth: 32, deck: 10, roof: roof);
        Assert.Equal(open, f.Redirect(out _, floor: 10, shoreZ: 2.25f));
        Assert.Equal(levels, f.TerrainQueries);
    }

    [Theory]
    [InlineData(null, 10)]
    [InlineData(5, 1)]
    public void GroundRouteDoesNotHideAShorterWalkOnTheVolunteersDeck(int? roof, int expectedDeck)
    {
        var f = new Fixture(1, depth: 32, deck: 1, roof: roof) { OtherDeck = 10 };
        Assert.True(f.Redirect(out var target, floor: 10, shoreZ: 2.25f));
        var stop = target!.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(expectedDeck, f.Coordinate(stop, "y"));
    }
}
