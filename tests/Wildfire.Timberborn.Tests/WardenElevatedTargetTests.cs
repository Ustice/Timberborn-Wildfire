using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed partial class WardenElevatedTargetTests
{
    [Theory]
    [InlineData(null, 30, 16)]
    [InlineData(9, 8, 8)]
    public void CheckEachLevelAboveAFlameOncePerSearch(int? roof, int wardenLevels, int volunteerLevels)
    {
        // No usable floor. All three rings are exhausted, but the column is shared.
        var f = new Fixture(1, deck: 32, depth: 32, roof: roof);
        Assert.False(f.Find(out _));
        Assert.Equal(wardenLevels, f.TerrainQueries);

        f.TerrainQueries = 0;
        Assert.Null(f.VolunteerApproach(16));
        Assert.Equal(volunteerLevels, f.TerrainQueries);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(17)]
    public void VolunteerStopsCheckingHeightAtTheFirstUsableDeck(int deck)
    {
        // At level 17 the only stop in range is exactly above the worker.
        var f = new Fixture(1, onlyStop: (4, 2), deck: deck, depth: 32);
        Assert.NotNull(f.VolunteerApproach(16, 2.5f));
        Assert.Equal(deck - 1, f.TerrainQueries);
    }

    [Fact]
    public void AnInterruptedApproachDoesNotExcludeTheFireOrOtherWorkers()
    {
        var fixture = new Fixture(1);
        Assert.True(fixture.Find(out var initial));
        var failures = fixture.FailedApproach(initial!);
        Assert.Equal("None", fixture.Reason(1.5f, failures, out var other));
        Assert.NotEqual(initial, other);
        Assert.Equal(fixture.FireIndex, other!.GetType().GetProperty("CellIndex")!.GetValue(other));
        Assert.True(fixture.Find(out var independent));
        Assert.Equal(initial, independent);
        Assert.False(fixture.StillBlocked(failures, initial!, 16));
    }

    [Fact]
    public void WardenTriesTheNearSideFirstWithoutMovingCloserToTheFlame()
    {
        var f = new Fixture(1);
        Assert.True(f.Find(out var target));
        var stop = target!.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(2.5f, f.Coordinate(stop, "x"));
        Assert.Equal(4.5f, f.Coordinate(stop, "z"));
        Assert.Equal(1, f.PathQueries);
    }

    [Fact]
    public void WardenDispatchSpendsOneBypassSearchOnlyAfterEveryDirectApproachFails()
    {
        var f = new Fixture(3);
        f.CoverRoad(1);
        Assert.True(f.DispatchAcrossRoad(out var sideLane));
        Assert.NotNull(sideLane);
        // Twelve possible stops, six lateral offsets and at most three
        // legs per offset. No extra path for the original obstruction.
        Assert.InRange(f.PathQueries, 1, 30);
        Assert.Null(f.VolunteerApproach(16));

        f.CoverRoad(4);
        f.PathQueries = 0;
        Assert.False(f.DispatchAcrossRoad(out var blocked));
        Assert.Null(blocked);
        Assert.InRange(f.PathQueries, 1, 30);

        f.CoverRoad(-1);
        f.PathQueries = 0;
        Assert.True(f.DispatchAcrossRoad(out var clear));
        Assert.Null(clear);
        Assert.Equal(1, f.PathQueries);
    }

    [Fact]
    public void ABlockedPreviewRetainsTheStopOnlyForASeparateShoreCheck()
    {
        var f = new Fixture(3, onlyStop: (4, 3));
        f.CoverRoad(4);
        var aim = f.VolunteerAim(16);
        Assert.NotNull(aim);
        Assert.NotNull(aim.GetType().GetProperty("Obstruction")!.GetValue(aim));
        var stop = aim.GetType().GetProperty("Approach")!.GetValue(aim)!;
        Assert.Equal(3.5f, f.Coordinate(stop, "z"));
        Assert.Null(f.VolunteerAim(2));
        Assert.Null(new Fixture(3, blockPaths: true).VolunteerAim(16));
        f.CoverRoad(-1);
        Assert.Equal(stop, f.VolunteerApproach(16));
    }

    [Fact]
    public void FirstVolunteerOfferLooksPastAStopOutsideTheWorkersRadius()
    {
        // Worker at (4,0), bell at (4,2), flame at (4,4). The first
        // east and west stops both exceed the two-tile departure limit.
        var f = new Fixture(1);
        var stop = f.VolunteerApproach(2);
        Assert.NotNull(stop);
        Assert.Equal(4.5f, f.Coordinate(stop, "x"));
        Assert.Equal(2.5f, f.Coordinate(stop, "z"));
        Assert.Equal(1, f.PathQueries);
    }

    [Fact]
    public void AnInRangeFireWithNoStopInTheDepartureRadiusDoesNotOfferDuty()
    {
        var f = new Fixture(1);
        Assert.Null(f.VolunteerApproach(2, .25f));
        Assert.Equal(0, f.MeshQueries);
        Assert.Equal(0, f.PathQueries);
    }

    [Theory]
    [InlineData(2.5f)]
    [InlineData(2.25f)]
    public void VolunteerRedirectSkipsFloorChecksThatCannotBeatTheBestRoute(float shoreZ)
    {
        var f = new Fixture(1);
        Assert.True(f.Redirect(out var target, shoreZ));
        Assert.Equal(f.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        var stop = target.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(4.5f, f.Coordinate(stop, "x"));
        Assert.Equal(2.5f, f.Coordinate(stop, "z"));
        Assert.Equal(1f, f.Coordinate(stop, "y"));
        // The fourth outer stop is at most a quarter tile from the bank.
        // Every other ring and every higher deck is farther away.
        Assert.InRange(f.MeshQueries, 1, 4);
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(3, 4)]
    public void OnlyOneSafeStopBesideAnUpperFire(int x, int z)
    {
        var f = new Fixture(3, onlyStop: (x, z));
        Assert.True(f.Find(out var target));
        var stop = target!.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(x + .5f, f.Coordinate(stop, "x"));
        Assert.Equal(z + .5f, f.Coordinate(stop, "z"));
        Assert.Equal(1, f.PathQueries);
        Assert.Equal(stop, f.VolunteerApproach(16));
        Assert.True(f.Redirect(out var redirect));
        Assert.Equal(target, redirect);
        Assert.NotNull(f.Reroute());
        Assert.Equal(4, f.PathQueries);

        f.CoverRoad(4);
        Assert.Null(f.VolunteerApproach(16));
        Assert.False(f.Redirect(out _));
        Assert.Null(f.Reroute());
    }

    [Theory]
    [InlineData(4, 4)] // Directly below a crown.
    [InlineData(2, 3)] // Beyond reach, even though within stopping tolerance.
    [InlineData(1, 4)] // Three tiles away.
    public void NoOfferWhenOnlyAnInvalidStopExists(int x, int z)
    {
        var f = new Fixture(3, onlyStop: (x, z));
        Assert.False(f.Find(out _));
        Assert.Null(f.VolunteerApproach(16));
        Assert.False(f.Redirect(out _));
        Assert.Null(f.Reroute());
        Assert.Equal(0, f.PathQueries);
    }

    [Fact]
    public void AnUnsafeOriginDoesNotRequestPathsForEveryStop()
    {
        var f = new Fixture(3);
        f.CoverRoad(4);
        Assert.Null(f.VolunteerApproach(16, startZ: 2.5f));
        Assert.Equal(0, f.PathQueries);
    }

    [Fact]
    public void OverlappingFlamesCheckEachThrowingPositionOncePerSearch()
    {
        // Only one floor exists. Both flames share all twelve stops on
        // that floor. The next search has to ask again.
        var f = new Fixture(1, blockPaths: true, secondFire: (4, 4, 2));
        Assert.False(f.Find(out _));
        Assert.Equal(12, f.PathQueries);
        Assert.False(f.Redirect(out _));
        Assert.Equal(24, f.PathQueries);
        Assert.False(f.Find(out _));
        Assert.Equal(36, f.PathQueries);
    }

    [Fact]
    public void WardenTriesAnAdjacentFlameWhenTheLastTargetReignites()
    {
        var fixture = new Fixture(1, secondFire: (5, 4, 1));
        Assert.Equal(fixture.FireIndex, fixture.ChosenCell());
        Assert.Equal(fixture.FireIndex + 1, fixture.ChosenCell(fixture.Sprayed(age: 15)));
        Assert.Equal(fixture.FireIndex, fixture.ChosenCell()); // Another Warden.
        Assert.Equal(fixture.FireIndex, fixture.ChosenCell(fixture.Sprayed(age: 16)));
    }

    [Fact]
    public void ARelitTreeStillGetsWaterWithoutAReachableNeighbour()
    {
        Check(new Fixture(1));
        Check(new Fixture(1, secondFire: (6, 4, 1))); // Two tiles away.
        Check(new Fixture(3, secondFire: (4, 4, 4))); // Touching but above throw height.

        static void Check(Fixture fixture) =>
            Assert.Equal(fixture.FireIndex, fixture.ChosenCell(fixture.Sprayed()));
    }

    [Theory]
    [InlineData(null, 1.5f, false, "NoFire", false)]
    [InlineData(1, 24.51f, false, "OutOfRange", false)]
    [InlineData(1, 24.5f, true, "NoSafeFire", true)]
    [InlineData(1, 24.5f, false, "None", true)]
    public void StationSeparatesAQuietWatchFromDistanceAndBlockedApproaches(
        int? height, float stationX, bool blocked, string reason, bool expectsRoute)
    {
        var fixture = new Fixture(height, blockPaths: blocked);
        Assert.Equal(reason, fixture.Reason(stationX));
        Assert.Equal(expectsRoute, fixture.PathQueries > 0);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void UpperFireCanBeTargetedFromAReachableGroundPosition(int height, bool expected)
    {
        var fixture = new Fixture(height);
        var found = fixture.Find(out var target);
        Assert.Equal(expected, found);
        if (!found) return;
        Assert.Equal(fixture.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        var approach = target.GetType().GetProperty("Approach")!.GetValue(target)!;
        Assert.Equal(1f, fixture.Coordinate(approach, "y"));
        Assert.True(fixture.PathQueries > 0);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void UpperFireDoesNotBypassBlockedPathsOrUnsafeGround(bool blockPaths, bool unsafeGround)
    {
        var fixture = new Fixture(2, blockPaths, unsafeGround);
        Assert.False(fixture.Find(out _));
    }

    [Theory]
    [InlineData(2.5f, 1f, 4.5f, true)]
    [InlineData(2.4f, 1f, 4.5f, true)] // Ordinary stopping tolerance.
    [InlineData(2f, 1f, 4.5f, false)]
    [InlineData(2.5f, .5f, 4.5f, false)]
    [InlineData(4.5f, 4f, 4.5f, false)]
    [InlineData(2.5f, 31f, 4.5f, true)]
    [InlineData(float.NaN, 1f, 4.5f, false)]
    public void ApplicationReachUsesActualPositionAndBoundedHeight(float x, float y, float z, bool expected)
    {
        var fixture = new Fixture(3);
        Assert.Equal(expected, fixture.InReach(x, y, z));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    public void BothCrewsCanPourFromAnOpenDeckButNotThroughARoof(int? roof, bool open)
    {
        var f = new Fixture(1, onlyStop: (2, 4), deck: 4, roof: roof);
        Assert.Equal(open, f.Find(out _));
        Assert.Equal(open, f.VolunteerApproach(16) is not null);
        Assert.Equal(open, f.Redirect(out _));
        if (!open) Assert.Equal(0, f.PathQueries);
    }

    [Fact]
    public void ARouteThatStopsShortDoesNotMakeAFireReachable()
    {
        var fixture = new Fixture(1, partialPath: true);
        Assert.False(fixture.Find(out _));
    }

    [Fact]
    public void AShortCrossingOfABurningCornerStillBlocksTheRoute()
    {
        var fixture = new Fixture(1, cornerFire: true);
        Assert.False(fixture.RouteTo(3.3f, 3.26f));
        Assert.True(fixture.RouteTo(3.3f, 3.34f));
    }

    [Theory]
    [InlineData(0x71f0, false)]
    [InlineData(0x71f1, true)]
    public void TheLastFuelRollEndsSuppressionEvenWhileTheCellIsHot(int word, bool target)
    {
        // Consecutive fuel states observed at the last burning oak at dawn.
        var fixture = new Fixture(1, fireCell: (ushort)word);
        Assert.Equal(target, fixture.Find(out _));
        Assert.Equal(target, fixture.Alarm(4.5f, 16) >= 0);
        Assert.Equal(target, fixture.StationaryThrow());
        Assert.Equal(target, fixture.Reroute() is not null);
        if (!target) Assert.Equal(0, fixture.PathQueries);
        Assert.False(fixture.RouteTo(4.5f, 4.5f));
    }

    [Fact]
    public void AVolunteerCanAimFromTheVerifiedBankOrArrivalWithoutAnotherWalk()
    {
        var fixture = new Fixture(3, blockPaths: true);
        Assert.True(fixture.StationaryThrow());
        Assert.True(fixture.StationaryThrow(alreadyRerouted: true));
        Assert.Equal(0, fixture.PathQueries);
        Assert.False(fixture.StationaryThrow(distantBell: true));
        Assert.False(fixture.StationaryThrow(distantOrigin: true));
        Assert.False(fixture.StationaryThrow(actualX: 3)); // Has left the assigned bank.
        Assert.False(new Fixture(3, unsafeGround: true).StationaryThrow());
        Assert.False(new Fixture(4).StationaryThrow());
        Assert.False(new Fixture(null).StationaryThrow());
    }

    [Fact]
    public void ALoadedVolunteerCanKeepTheSameSafeWalkAfterLosingTheTarget()
    {
        var fixture = new Fixture(3, blockPaths: true);
        Assert.True(fixture.KeepApproach());
        Assert.True(fixture.KeepApproach(alreadyRerouted: true));
        Assert.False(fixture.KeepApproach(authorized: false));
        Assert.False(fixture.KeepApproach(distantBell: true));
        Assert.False(fixture.KeepApproach(distantOrigin: true));
        Assert.False(new Fixture(1, unsafeGround: true).KeepApproach());
        Assert.False(new Fixture(4).KeepApproach());
        Assert.False(new Fixture(null).KeepApproach());
        Assert.False(new Fixture(1, fireCell: PackedCell.Pack(0, 10, 3, 0, 1, 4)).KeepApproach());
        Assert.Equal(0, fixture.PathQueries);
    }

    [Fact]
    public void ASpentOakLeavesOneWardenApproachInReachOfTheSecondTree()
    {
        // At step 798 the last fuel band vanishes while the old target still shows flame.
        var fixture = new Fixture(1, blockPaths: true, secondFire: (2, 3, 1), spentFirst: true);
        Assert.Equal(new FireGrid(9, 9, 5).ToIndex(2, 3, 1), fixture.WardenReplacement(2, 4));
        Assert.Equal(-1, fixture.WardenReplacement(4, 6));
        Assert.Equal(-1, fixture.WardenReplacement(2, 4, distantStation: true));
        Assert.Equal(-1, new Fixture(1, unsafeGround: true).WardenReplacement(2, 4));
        Assert.Equal(0, fixture.PathQueries);
    }

    [Fact]
    public void AnArrivedWardenCanMoveToTheOtherFarmhouseAfterTheFirstGoesOut()
    {
        // Two tiles between the fires, two tiles back from the first flame.
        // The second farmhouse is beyond throwing range from this stop.
        var fixture = new Fixture(1, secondFire: (2, 4, 1), spentFirst: true);
        Assert.Equal(-1, fixture.WardenReplacement(4, 2, actualX: 4.5f));
        Assert.Equal(new FireGrid(9, 9, 5).ToIndex(2, 4, 1), fixture.RedirectFromStop());
        Assert.True(fixture.PathQueries > 0);
        Assert.Equal(-1, fixture.RedirectFromStop(displaced: true));
        Assert.Equal(-1, fixture.RedirectFromStop(distantStation: true));
        Assert.Equal(-1, new Fixture(1, spentFirst: true).RedirectFromStop());
        Assert.Equal(-1, new Fixture(1, secondFire: (2, 4, 1), spentFirst: true, blockPaths: true).RedirectFromStop());
        Assert.Equal(-1, new Fixture(1, secondFire: (2, 4, 1), spentFirst: true, unsafeGround: true).RedirectFromStop());
    }

    [Fact]
    public void AnArrivedWardenMustBeAbleToAimFromTheActualStoppingPoint()
    {
        var fixture = new Fixture(1, blockPaths: true, secondFire: (4, 3, 1), spentFirst: true);
        var second = new FireGrid(9, 9, 5).ToIndex(4, 3, 1);
        Assert.Equal(second, fixture.WardenReplacement(2, 4));
        Assert.Equal(second, fixture.WardenReplacement(2, 4, actualX: 2.6f));
        // In stopping proximity, but the diagonal is just beyond throw range.
        Assert.Equal(-1, fixture.WardenReplacement(2, 4, actualX: 2.4f));
        // In reach of the flame, but no longer at the planned stop.
        Assert.Equal(-1, fixture.WardenReplacement(2, 4, actualX: 3.5f));
        Assert.Equal(-1, fixture.WardenReplacement(2, 4, distantStation: true, actualX: 2.6f));
        Assert.Equal(0, fixture.PathQueries);
    }

    [Fact]
    public void FoamFollowUpLooksForADifferentFlameBeforeResortingToOrdinaryDispatch()
    {
        // The first oak is closer and already burning again.
        var fixture = new Fixture(1, blockPaths: true, secondFire: (4, 3, 1));
        Assert.Equal(new FireGrid(9, 9, 5).ToIndex(4, 3, 1),
            fixture.WardenReplacement(2, 4, actualX: 2.5f));
        Assert.Equal(-1, new Fixture(1).WardenReplacement(2, 4, actualX: 2.5f));
        Assert.Equal(-1, new Fixture(1, unsafeGround: true, secondFire: (4, 3, 1))
            .WardenReplacement(2, 4, actualX: 2.5f));
        Assert.Equal(0, fixture.PathQueries);
    }

    [Fact]
    public void LoadedVolunteerFindsTheNearestSafeAlternateForTheSameUpperFire()
    {
        var fixture = new Fixture(3);
        var alternate = fixture.Reroute();
        Assert.NotNull(alternate);
        Assert.Null(fixture.RerouteAgain(alternate));
        var type = alternate.GetType();
        Assert.Equal(fixture.FireIndex, type.GetProperty("FireCell")!.GetValue(alternate));
        var approach = type.GetProperty("Approach")!.GetValue(alternate)!;
        Assert.Equal(4.5f, fixture.Coordinate(approach, "x"));
        Assert.Equal(1f, fixture.Coordinate(approach, "y"));
        Assert.Equal(2.5f, fixture.Coordinate(approach, "z"));
    }

    [Fact]
    public void AnAlternateCannotBypassTheBellOrNativeNavigation()
    {
        var fixture = new Fixture(1);
        Assert.Null(fixture.Reroute(authorized: false));
        Assert.Null(fixture.Reroute(extinguished: true));
        Assert.Null(fixture.Reroute(outOfRange: true));
        Assert.Null(new Fixture(1, unsafeGround: true).Reroute());
        Assert.Null(new Fixture(1, partialPath: true).Reroute());
        Assert.Null(new Fixture(1, blockPaths: true).Reroute());
        Assert.Null(new Fixture(4).Reroute());
    }

    [Fact]
    public void RedirectAllowsAThrowFromTheDutyBoundaryToAnElevatedFlame()
    {
        var fixture = new Fixture(3, rows: 23);
        Assert.True(fixture.Redirect(out var target, shoreZ: 8.5f, bellZ: 12.5f, workplaceZ: 22.5f));
        Assert.Equal(fixture.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        Assert.False(fixture.Redirect(out _, shoreZ: 8.5f, bellZ: 12.5f, workplaceZ: 22.6f));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    public void RedirectKeepsTheReachableEdgeWhenNearerFlamesAreBeyondTheVolunteersDuty(int nearer)
    {
        // The bank is 16 tiles from work. The bell covers the whole fire,
        // but none of the first four rows has a throwing stop inside duty.
        var fixture = new Fixture(null, rows: 23);
        for (int i = 0; i < nearer; i++) fixture.Ignite(i % 8, i / 8, 1);
        int edge = fixture.Ignite(4, 14, 1);

        Assert.True(fixture.Redirect(out var target, shoreZ: 6.5f, bellZ: 12.5f, workplaceZ: 22.5f));
        Assert.Equal(edge, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
    }

    [Fact]
    public void AVolunteerOnACliffCanRedirectToTheValleyAtTheEdgeOfDuty()
    {
        var fixture = new Fixture(1, onlyStop: (4, 6), deck: 16, rows: 24, depth: 17);
        Assert.True(fixture.Redirect(out var target, shoreZ: 8.5f, bellZ: 9.5f, workplaceZ: 22.5f, floor: 16));
        Assert.Equal(fixture.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        Assert.False(fixture.Redirect(out _, shoreZ: 8.5f, bellZ: 9.5f, workplaceZ: 22.6f, floor: 16));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void FlamesAboveTheDutySphereDoNotHideAGroundFireOnRedirect(int nearer)
    {
        // Even the nearest possible deck is 12 across and 11 up from
        // work. All these flames are in bell range and closer to the bank.
        var fixture = new Fixture(null, rows: 24, depth: 15);
        for (int i = 0; i < nearer; i++) fixture.Ignite(i % 8, 5 + i / 8, 14);
        int ground = fixture.Ignite(4, 21, 1);

        Assert.True(fixture.Redirect(out var target, shoreZ: 6.5f, bellZ: 12.5f, workplaceZ: 22.5f));
        Assert.Equal(ground, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
    }

    [Fact]
    public void VolunteerCanReachAnotherBurningCellWithoutExtendingCoverage()
    {
        var fixture = new Fixture(2);
        Assert.True(fixture.Redirect(out var target));
        Assert.Equal(fixture.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        Assert.False(fixture.Redirect(out _, bellZ: 30));
        Assert.False(fixture.Redirect(out _, workplaceZ: 30));
        Assert.False(new Fixture(1, unsafeGround: true).Redirect(out _));
        Assert.False(new Fixture(1, partialPath: true).Redirect(out _));
        Assert.False(new Fixture(1, blockPaths: true).Redirect(out _));
        Assert.False(new Fixture(4).Redirect(out _));
    }

    // Real selector and FireSafetyField with supplied native navigation and field readback.
    // This establishes admission geometry, not native NavMesh availability or physical application.
    [Fact]
    public void AlarmCoverageIsIndependentOfTheKeepersPathAndUsesTheStationsOwnRadius()
    {
        var fixture = new Fixture(1, blockPaths: true);
        Assert.Equal(fixture.FireIndex, fixture.Alarm(20.5f, 16));
        Assert.Equal(-1, fixture.Alarm(20.51f, 16));
        Assert.Equal(fixture.FireIndex, fixture.Alarm(24.5f, 20));
        Assert.Equal(-1, new Fixture(null).Alarm(4.5f, 16));
        Assert.Equal(0, fixture.PathQueries);
        Assert.Equal("NoSafeFire", fixture.Reason(20.5f));
        Assert.True(fixture.PathQueries > 0);
    }

    [Fact]
    public void LoadedBucketTakesOneBypassButOnlyTheLastStopIsTheThrowingPosition()
    {
        var f = new Fixture(3);
        f.CoverRoad(2);
        var trip = f.RouteBucket();
        Assert.NotNull(trip);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
        var type = trip.GetType();
        object? Read(string property) => type.GetProperty(property, flags)!.GetValue(trip);
        var aim = Read("Approach");
        Assert.True((bool)Read("Rerouted")!);
        Assert.InRange(f.PathQueries, 2, 31);
        int searches = f.PathQueries;
        for (int i = 0; i < 2; i++)
        {
            Assert.NotNull(Read("Bypass"));
            Assert.NotEqual(aim, Read("NextStop"));
            Assert.Equal(f.FireIndex, Read("FireCell"));
            Assert.Null(f.RouteBucket(trip));
            trip = type.GetMethod("AfterBend", flags)!.Invoke(trip, null)!;
        }
        Assert.Null(Read("Bypass"));
        Assert.Equal(aim, Read("NextStop"));
        Assert.Null(f.RouteBucket(trip));
        Assert.Equal(searches, f.PathQueries);
    }

    [Fact]
    public void ResumedBucketUsesCurrentAirAndKeepsTheSameTarget()
    {
        var f = new Fixture(3);
        f.CoverRoad(2);
        var original = f.RouteBucket();
        Assert.NotNull(original);
        var via = original.GetType().GetProperty("Bypass", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.NotNull(via.GetValue(original));
        f.CoverRoad(4);
        Assert.Null(f.RouteBucket(original, resume: true));
        f.CoverRoad(-1);
        var restored = f.RouteBucket(original, resume: true);
        Assert.NotNull(restored);
        Assert.Null(via.GetValue(restored));
        Assert.Null(f.RouteBucket(restored));
    }

    [Fact]
    public void BucketCannotBypassAClosedCrossingOrAFinishedFire()
    {
        var f = new Fixture(3);
        f.CoverRoad(4);
        Assert.Null(f.RouteBucket());
        var spent = new Fixture(3, spentFirst: true);
        spent.CoverRoad(2);
        Assert.Null(spent.RouteBucket());
        Assert.Equal(0, spent.PathQueries);
    }
}
