namespace Wildfire.Core.Tests;

public class FireWalkTests
{
    private static readonly FireGrid Grid = new(8, 8, 5);
    private readonly ushort[] _cells = new ushort[Grid.CellCount];
    private readonly uint[] _gas = new uint[Grid.CellCount];
    private WalkHazards Field => new(Grid, _cells, _gas);

    private void Ignite(int x, int y, int height = 1) =>
        _cells[Grid.ToIndex(x,y,height)] = PackedCell.Pack(8, 10, 3, 0, 1, 4);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdleBeaverCanCrossWidePlumeOnlyToGetOut(bool overhead)
    {
        var smoke = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        for (int x = 1; x <= 4; x++)
            _gas[Grid.ToIndex(x, 4, overhead ? 2 : 1)] = smoke;
        WalkPoint start = new(1.5, 4.5, 1), clear = new(5.5, 4.5, 1);
        var escape = FireWalk.ForIdleRetreat(Field, start);
        Assert.False(escape.CanStop);
        Assert.True(escape.Advance(clear));
        Assert.True(escape.CanStop);
        Assert.False(escape.Advance(start));
        Assert.False(FireWalk.ForIdleRetreat(Field, clear).Advance(start));
        Assert.False(new FireWalk(Field, start, escaping: true).Advance(clear));
    }

    [Fact]
    public void IdleRetreatDoesNotCrossFlamesOrRenewItsAllowanceAtCorners()
    {
        for (int x = 0; x < 7; x++)
            _cells[Grid.ToIndex(x, 4, 1)] = PackedCell.Pack(0, 3, 0, 0, 0, 0);
        WalkPoint start = new(.5, 4.5, 1), end = new(7.5, 4.5, 1);
        var escape = FireWalk.ForIdleRetreat(Field, start);
        Assert.True(escape.Advance(new(4.5, 4.5, 1)));
        Assert.False(escape.Advance(end));
        Ignite(5, 4, 2);
        Assert.False(FireWalk.ForIdleRetreat(Field, new(3.5, 4.5, 1)).Advance(end));
    }

    [Fact]
    public void RouteMarkerTracksTheBlockingLevelAndDisappearsAsAirClears()
    {
        WalkPoint foot = new(3.5, 4.5, 1);
        int low = Grid.ToIndex(3, 4, 1), high = Grid.ToIndex(3, 4, 2);
        _gas[high] = new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack();
        _cells[low] = PackedCell.Pack(0, 2, 0, 0, 0, 0);
        Assert.Equal(new RouteHazardSite(3, 4, 2, RouteHazard.TaintedSmoke), Field.Inspect(foot));
        Ignite(3, 4);
        Assert.Equal(new RouteHazardSite(3, 4, 1, RouteHazard.Flames), Field.Inspect(foot));
        _gas[high] = 0;
        _cells[low] = PackedCell.Pack(0, 2, 0, 0, 0, 0);
        Assert.Equal(new RouteHazardSite(3, 4, 1, RouteHazard.Heat), Field.Inspect(foot));
        _cells[low] = 0;
        _gas[high] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        Assert.Equal(new RouteHazardSite(3, 4, 2, RouteHazard.Smoke), Field.Inspect(foot));
        _gas[high] = new WildfireTransportFieldState(7, 2, 0, 3, 7, false).Pack();
        Assert.Null(Field.Inspect(foot));
        Assert.Null(Field.Inspect(new(3, 4, 4)));
        Assert.Null(Field.Inspect(new(3, 4, 5)));
    }

    [Fact]
    public void AlreadyHotWandererCanCrossWarmAirButNotNewFlames()
    {
        WalkPoint start = new(1.5, 4.5, 1), end = new(4.5, 4.5, 1);
        int current = Grid.ToIndex(1, 4, 1), next = Grid.ToIndex(2, 4, 2);
        _cells[current] = PackedCell.Pack(0, 3, 0, 0, 0, 0);
        _cells[next] = PackedCell.Pack(0, 5, 0, 0, 0, 0);
        Assert.True(FireWalk.ForIdleRetreat(Field, start).Advance(end));
        Assert.False(new FireWalk(Field, start, true).Advance(end));
        _cells[next] = PackedCell.Pack(0, 6, 0, 0, 0, 0);
        Assert.False(FireWalk.ForIdleRetreat(Field, start).Advance(end));
        _cells[next] = PackedCell.Pack(1, 0, 1, 0, 0, 1);
        Assert.False(FireWalk.ForIdleRetreat(Field, start).Advance(end));
        Ignite(1, 4);
        Assert.False(FireWalk.ForIdleRetreat(Field, start).Advance(end));
        _cells[next] = 0;
        Assert.True(FireWalk.ForIdleRetreat(Field, start).Advance(end));
    }

    [Fact]
    public void ARouteMarkerAppearsExactlyWhenStandingHereWouldBeUnsafe()
    {
        var random = new Random(3227);
        for (int i = 0; i < _cells.Length; i++)
        {
            _cells[i] = i % 4 == 0 ? (ushort)random.Next(65536) : (ushort)0;
            _gas[i] = i % 3 == 0 ? (uint)random.Next(65536) : 0;
        }
        for (int i = 0; i < _cells.Length; i++)
        {
            var (x, y, z) = Grid.FromIndex(i);
            WalkPoint p = new(x, y, z);
            int expected = 0;
            for (int h = z; h < Math.Min(Grid.Depth, z + 2); h++)
            {
                var j = Grid.ToIndex(x, y, h);
                var gas = WildfireTransportFieldState.Unpack(_gas[j]);
                expected = Math.Max(expected, PackedCell.BurningLevel(_cells[j]) * 4 + PackedCell.Heat(_cells[j]));
                if (gas.Smoke >= 3) expected = Math.Max(expected, 2);
                if (gas.Smoke > 0 && gas.SmokeContamination > 0) expected = Math.Max(expected, 3);
            }
            Assert.Equal(expected, Field.Risk(p));
            Assert.Equal(expected >= 2, Field.Inspect(p).HasValue);
        }
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(1, 1)]
    public void FirstBlockedIntervalReportsFeetEvenForSmokeOverhead(byte smoke, byte contamination)
    {
        foreach (int x in new[] { 3, 5 })
            _gas[Grid.ToIndex(x, 4, 2)] = new WildfireTransportFieldState(0, smoke, contamination, 0, 0, false).Pack();
        var walk = new FireWalk(Field, new(1.5, 4.5, 1), false);
        Assert.False(walk.Advance(new(6.5, 4.5, 1)));
        Assert.Equal(new WalkPoint(3.5, 4.5, 1), walk.Obstruction);
        var reverse = new FireWalk(Field, new(6.5, 4.5, 1), false);
        Assert.False(reverse.Advance(new(1.5, 4.5, 1)));
        Assert.Equal(new WalkPoint(5.5, 4.5, 1), reverse.Obstruction);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(2, 3)]
    public void CornerConflictReportsTheDangerousNeighbor(int x, int y)
    {
        Ignite(x, y);
        var walk = new FireWalk(Field, new(2.5, 2.5, 1), false);
        Assert.False(walk.Advance(new(3.5, 3.5, 1)));
        Assert.Equal(new WalkPoint(x + .5, y + .5, 1), walk.Obstruction);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    public void AWaypointCannotHideTheOtherSideOfADiagonal(bool reverse, int height)
    {
        Ignite(2, 2, height);
        WalkPoint west = new(2.5, 3.5, 1), south = new(3.5, 2.5, 1), corner = new(3, 3, 1);
        var (start, end) = reverse ? (south, west) : (west, south);
        var direct = new FireWalk(Field, start, false);
        Assert.False(direct.Advance(end));

        var split = new FireWalk(Field, start, false);
        Assert.True(split.Advance(corner));
        Assert.True(split.CanStop);
        Assert.True(split.Advance(corner));
        Assert.False(split.Advance(end));
        Assert.Equal(direct.Obstruction, split.Obstruction);
        Assert.False(split.CanStop);
    }

    [Theory]
    [InlineData(2.5, 3.5, 1, true)]
    [InlineData(2.5, 3.5, 2, true)]
    [InlineData(2.5, 3.5, 3, false)]
    [InlineData(3.5, 2.5, 1, true)]
    [InlineData(3.5, 2.5, 2, true)]
    [InlineData(3.5, 2.5, 3, false)]
    public void SplitClimbUsesTheApproachFloorForSmoke(double fromX, double toX, int smokeHeight, bool blocked)
    {
        _gas[Grid.ToIndex((int)fromX, 2, smokeHeight)] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        WalkPoint start = new(fromX, 3.5, 1.5), end = new(toX, 2.5, 2.5);
        var direct = FireWalk.ForIdleRetreat(Field, start);
        var split = FireWalk.ForIdleRetreat(Field, start);
        Assert.True(split.Advance(new(3, 3, 2)));
        Assert.Equal(!blocked, direct.Advance(end));
        Assert.Equal(!blocked, split.Advance(end));
        Assert.Equal(direct.Obstruction, split.Obstruction);
    }

    [Fact]
    public void TheClimbStillChecksTheWaypointItself()
    {
        Ignite(3, 3, 3);
        var walk = new FireWalk(Field, new(3.5, 3.5, 1.5), false);
        Assert.False(walk.Advance(new(3, 3, 2)));
        Assert.Equal(new WalkPoint(3.5, 3.5, 2), walk.Obstruction);
    }

    [Fact]
    public void TouchingTheWaypointDoesNotCommitToCrossingIt()
    {
        Ignite(2, 2);
        WalkPoint start = new(2.5, 3.5, 1), corner = new(3, 3, 1);
        var walk = new FireWalk(Field, start, false);
        Assert.True(walk.Advance(corner));
        var turn = walk;
        Assert.True(turn.Advance(new(3.5, 3.5, 1)));
        Assert.True(turn.CanStop);
        Assert.Null(turn.Obstruction);
        Assert.True(walk.Advance(start));
        Assert.True(walk.CanStop);
    }

    [Fact]
    public void AWaypointDoesNotSpendAnEscapeAllowanceTwiceAtTheSameCorner()
    {
        uint smoke = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        _gas[Grid.ToIndex(2, 3, 1)] = _gas[Grid.ToIndex(2, 2, 1)] = smoke;
        WalkPoint start = new(2.5, 3.5, 1), end = new(3.5, 2.5, 1);
        var direct = new FireWalk(Field, start, true);
        Assert.True(direct.Advance(end));
        var split = new FireWalk(Field, start, true);
        Assert.True(split.Advance(new(3, 3, 1)));
        Assert.True(split.Advance(end));
        Assert.True(split.CanStop);
        Assert.Equal(direct.Distance, split.Distance, 10);
    }

    [Fact]
    public void RejectedEndpointsAndInvalidStartsDoNotInventAnObstruction()
    {
        var walk = new FireWalk(Field, new(1, 1, 1), false);
        Assert.False(walk.Advance(new(-1, 1, 1)));
        Assert.Null(walk.Obstruction);
        Ignite(1, 1);
        walk = new FireWalk(Field, new(1, 1, 1), false);
        Assert.False(walk.Advance(new(6, 1, 1)));
        Assert.Null(walk.Obstruction);
    }

    [Fact]
    public void BothDirectionsAgreeWithClippingAgainstABurningTile()
    {
        Ignite(3, 4);
        var column = new BurningColumn(3, 4);
        var random = new Random(2651);
        for (int i=0; i<10000; i++)
        {
            var a = new WalkPoint(random.NextDouble()*8, random.NextDouble()*8, 1);
            var b = new WalkPoint(random.NextDouble()*8, random.NextDouble()*8, 1);
            bool clear = !column.Crosses(a.X, a.Y, b.X, b.Y);
            var forward = new FireWalk(Field, a, false);
            var reverse = new FireWalk(Field, b, false);
            Assert.Equal(clear, forward.Advance(b));
            Assert.Equal(clear, reverse.Advance(a));
        }
    }

    [Fact]
    public void ASharedCornerAndAChangedFloorAreChecked()
    {
        Ignite(3, 2);
        var ground = new FireWalk(Field, new(2.5, 2.5, 1), false);
        Assert.False(ground.Advance(new(3.5, 3.5, 1)));
        var bridge = new FireWalk(Field, new(2.5, 2.5, 2), false);
        Assert.True(bridge.Advance(new(3.5, 3.5, 2)));
        Assert.False(bridge.Advance(new(3.5, 2.5, 1)));
        Assert.False(bridge.CanStop);
    }

    [Fact]
    public void ExposureEndsAtTheFirstSafeCellAndCannotRestart()
    {
        Ignite(0, 1);
        Ignite(2, 1);
        var walk = new FireWalk(Field, new(.5,1.5,1), true);
        Assert.False(walk.CanStop);
        Assert.True(walk.Advance(new(1.1,1.5,1)));
        Assert.True(walk.CanStop);
        Assert.False(walk.Advance(new(2,1.5,1)));
        Assert.False(walk.Advance(new(1.2,1.5,1)));
    }

    [Theory]
    [InlineData(.5, true)]
    [InlineData(.499, false)]
    public void EscapeBudgetMeasuresDistanceThroughTheLastUnsafeCell(double start, bool allowed)
    {
        Ignite(0, 1);
        Ignite(1, 1);
        var walk = new FireWalk(Field, new(start,1.5,1), true);
        Assert.True(walk.Advance(new(1.25,1.5,1)));
        Assert.Equal(allowed,walk.Advance(new(2.5,1.5,1)));
        Assert.Equal(allowed,walk.CanStop);
    }

    [Fact]
    public void SmokeAtHeadHeightBlocksAWalkButSmokeAboveItDoesNot()
    {
        _gas[Grid.ToIndex(3, 1, 2)] = new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack();
        var walk = new FireWalk(Field, new(2,1,1), false);
        Assert.False(walk.Advance(new(4,1,1)));
        var below = new FireWalk(Field, new(4,1,0), false);
        Assert.True(below.Advance(new(2,1,0)));
        Assert.Equal(2, below.Distance);
    }

    [Fact]
    public void InvalidCoordinatesAndTruncatedFieldsCannotAuthorizeAWalk()
    {
        Assert.False(new FireWalk(Field, new(double.NaN, 0, 0), false).CanStop);
        var walk = new FireWalk(Field, new(1,1,1), true);
        Assert.False(walk.Advance(new(1,1,5)));
        var invalid = new WalkHazards(Grid, _cells, Array.Empty<uint>());
        Assert.False(new FireWalk(invalid, new(0,0,1), false).CanStop);
    }
}
