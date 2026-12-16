using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenElevatedTargetTests
{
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
        Assert.Equal(0, f.PathQueries);
    }

    [Fact]
    public void OverlappingFlamesCheckEachThrowingPositionOncePerSearch()
    {
        // Four directions at three valid heights. The two flames share
        // eight candidate stops. The next search has to ask again.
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
    [InlineData(float.NaN, 1f, 4.5f, false)]
    public void ApplicationReachUsesActualPositionAndBoundedHeight(float x, float y, float z, bool expected)
    {
        var fixture = new Fixture(3);
        Assert.Equal(expected, fixture.InReach(x, y, z));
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
    public void VolunteerCanReachAnotherBurningCellWithoutExtendingCoverage()
    {
        var fixture = new Fixture(2);
        Assert.True(fixture.Redirect(out var target));
        Assert.Equal(fixture.FireIndex, target!.GetType().GetProperty("CellIndex")!.GetValue(target));
        Assert.False(fixture.Redirect(out _, distantBell: true));
        Assert.False(fixture.Redirect(out _, distantWorkplace: true));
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

    private sealed class Fixture
    {
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        private readonly Assembly _mod;
        private readonly object _selector;
        private readonly object _safety;
        internal readonly int FireIndex;
        internal int PathQueries;
        private readonly uint[] _air = new uint[9 * 9 * 5];
        internal Fixture(int? height, bool blockPaths = false, bool unsafeGround = false, bool partialPath = false,
            bool cornerFire = false, ushort? fireCell = null, (int X, int Y, int Z)? secondFire = null, bool spentFirst = false)
        {
            _mod = _native.LoadMod();
            var grid = new FireGrid(9, 9, 5);
            var cells = new ushort[grid.CellCount];
            FireIndex = grid.ToIndex(4, 4, height ?? 1);
            if (height.HasValue) cells[FireIndex] = fireCell ?? PackedCell.Pack(8, 10, 3, 0, 1, 4);
            if (cornerFire) cells[grid.ToIndex(2, 1, 1)] = cells[FireIndex];
            if (secondFire is { } other) cells[grid.ToIndex(other.X, other.Y, other.Z)] = cells[FireIndex];
            if (spentFirst) cells[FireIndex] = PackedCell.Pack(0, 10, 3, 0, 1, 3);
            if (unsafeGround)
                foreach (var (x, y) in new[] { (2, 4), (6, 4), (4, 2), (4, 6) })
                    cells[grid.ToIndex(x, y, 1)] = PackedCell.Pack(1, 3, 0, 0, 1, 0);
            var navigation = NativePersistenceProxy.Create(T("Timberborn.Navigation", "INavigationService"), (method, args) =>
            {
                if (method.Name == "IsOnNavMesh") return Coordinate(args[0]!, "y") == 1;
                if (method.Name == "InStoppingProximity")
                    return new[] { "x", "y", "z" }.All(axis => Math.Abs(Coordinate(args[0]!, axis) - Coordinate(args[1]!, axis)) < .25f);
                if (method.Name != "FindPath") throw new NotSupportedException(method.Name);
                PathQueries++;
                if (blockPaths || Coordinate(args[1]!, "y") != 1) return false;
                var path = (IList)args[2]!;
                path.Add(Activator.CreateInstance(T("Timberborn.Navigation", "PathCorner"), partialPath ? args[0] : args[1], 1f, 0));
                return true;
            });
            var runtime = RuntimeHelpers.GetUninitializedObject(Mod("Runtime.TimberbornFireRuntime"));
            var initialization = New("Runtime.TimberbornRuntimeInitialization");
            var store = NativePersistenceProxy.Create(Mod("Settings.IWildfireReleaseSettingsStore"),
                (method, _) => method.Name == "get_SourceName" ? "fixture" : method.ReturnType.GetMethod("Missing")!.Invoke(null, null));
            Set(runtime, "_releaseSettings", New("Settings.WildfireReleaseSettings", store));
            Set(runtime, "_resources", New("Resources.NativeResourceCoordinator"));
            Set(runtime, "<Initialization>k__BackingField", initialization);
            initialization.GetType().GetMethod("Load")!.Invoke(initialization, null);
            initialization.GetType().GetMethod("Update")!.Invoke(initialization,
                [(Func<FireGrid>)(() => grid), (Func<bool>)(() => true), (Action<FireGrid>)(_ => { })]);
            var simulator = NativePersistenceProxy.Create(typeof(IGpuFireSimulator), (method, _) => method.Name switch
            {
                "get_Width" => grid.Width, "get_Height" => grid.Height, "get_Depth" => grid.Depth,
                _ => throw new NotSupportedException(method.Name)
            });
            Set(runtime, "_fireSystem", New("Runtime.TimberbornFireSystem", simulator));
            Set(runtime, "_observedCellsReader", NativePersistenceProxy.Create(Mod("Simulation.ITimberbornCellFieldReader"), (_, _) => cells));
            Set(runtime, "_observedTransportReader", NativePersistenceProxy.Create(Mod("Simulation.ITimberbornTransportFieldReader"), (_, _) => _air));
            _safety = New("FireSafety.FireSafetyField", runtime, navigation);
            _selector = New("FireResponse.WardenTargetSelector", _safety);
        }
        internal object? VolunteerApproach(int range, float startZ = .5f)
        {
            var method = _selector.GetType().GetMethod("TryFindVolunteerTarget", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] args = [Vector(4.5f, 1, startZ), Vector(4.5f, 1, 2.5f), range, null];
            if (!(bool)method.Invoke(_selector, args)!) return null;
            return args[3]!.GetType().GetProperty("Approach")!.GetValue(args[3]);
        }

        internal bool Redirect(out object? target, bool distantBell = false, bool distantWorkplace = false)
        {
            var shore = Vector(4.5f, 1, .5f);
            var far = Vector(30, 1, 1);
            var method = _selector.GetType().GetMethod("TryRedirect", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method);
            object?[] args = [shore, distantBell ? far : shore, distantWorkplace ? far : shore, 16, null];
            bool found = (bool)method.Invoke(_selector, args)!;
            target = args[4];
            return found;
        }

        internal bool StationaryThrow(bool distantBell = false, bool distantOrigin = false, float actualX = 2.5f,
            bool alreadyRerouted = false)
        {
            var footing = Vector(2.5f, 1, 4.5f);
            var bank = alreadyRerouted ? Vector(.5f, 1, .5f) : footing;
            var far = Vector(30, 1, 1);
            var trip = New("FireBell.BorrowedWaterTrip", null!, null!, bank, 0,
                alreadyRerouted ? footing : Vector(6.5f, 1, 4.5f), null!, (Func<bool>)(() => true));
            var type = trip.GetType();
            var rerouted = type.GetProperty("Rerouted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            rerouted.SetValue(trip, alreadyRerouted);
            var chosen = type.GetMethod("AimFrom", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, distantOrigin ? far : bank, distantBell ? far : bank, footing, Vector(actualX, 1, 4.5f)]);
            if (chosen is null) return false;
            Assert.Equal(FireIndex, type.GetProperty("FireCell")!.GetValue(chosen));
            Assert.Equal(footing, type.GetProperty("Approach")!.GetValue(chosen));
            Assert.Equal(bank, type.GetProperty("Shore")!.GetValue(chosen));
            Assert.Equal(alreadyRerouted, rerouted.GetValue(chosen));
            return true;
        }

        internal int WardenReplacement(int x, int y, bool distantStation = false, float? actualX = null)
        {
            var station = distantStation ? Vector(30, 1, 1) : Vector(6.5f, 1, 6.5f);
            var approach = Vector(x + .5f, 1, y + .5f);
            var previous = New("FireResponse.WardenTarget", FireIndex, approach);
            return (int)_selector.GetType().GetMethod("ReplacementAtApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, [station, previous, actualX.HasValue ? Vector(actualX.Value, 1, y + .5f) : null])!;
        }

        internal bool KeepApproach(bool authorized = true, bool alreadyRerouted = false,
            bool distantBell = false, bool distantOrigin = false)
        {
            var approach = Vector(2.5f, 1, 4.5f);
            var origin = Vector(.5f, 1, .5f);
            var far = Vector(30, 1, 1);
            var trip = New("FireBell.BorrowedWaterTrip", null!, null!, origin, 0,
                approach, null!, (Func<bool>)(() => authorized));
            var type = trip.GetType();
            var rerouted = type.GetProperty("Rerouted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            rerouted.SetValue(trip, alreadyRerouted);
            var next = type.GetMethod("KeepApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, distantOrigin ? far : origin, distantBell ? far : origin]);
            if (next is null) return false;
            Assert.Equal(FireIndex, type.GetProperty("FireCell")!.GetValue(next));
            Assert.Equal(approach, type.GetProperty("Approach")!.GetValue(next));
            Assert.Equal(alreadyRerouted, rerouted.GetValue(next));
            return true;
        }

        internal void CoverRoad(int radius)
        {
            Array.Clear(_air);
            var grid = new FireGrid(9, 9, 5);
            for (int x = 4 - radius; x <= 4 + radius; x++)
                _air[grid.ToIndex(x, 2, 2)] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        }

        internal object? RouteBucket(object? trip = null, bool resume = false)
        {
            var start = Vector(4.5f, 1, .5f);
            trip ??= New("FireBell.BorrowedWaterTrip", null!, null!, start, FireIndex,
                Vector(4.5f, 1, 6.5f), null!, (Func<bool>)(() => true));
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var bend = trip.GetType().GetProperty("Bypass", hidden)!.GetValue(trip);
            return trip.GetType().GetMethod(resume ? "ResumeBypass" : "Reroute", hidden)!
                .Invoke(trip, resume ? [_safety, start, start, bend] : [_safety, start, start]);
        }

        internal object? Reroute(bool authorized = true, bool extinguished = false, bool outOfRange = false)
        {
            var start = Vector(4.5f, 1, .5f);
            var trip = New("FireBell.BorrowedWaterTrip", null!, null!, start, extinguished ? 0 : FireIndex,
                Vector(6.5f, 1, 4.5f), null!, (Func<bool>)(() => authorized));
            return trip.GetType().GetMethod("AlternateApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(trip, [_safety, outOfRange ? Vector(23, 1, 1) : start, start]);
        }

        internal object? RerouteAgain(object trip) => trip.GetType()
            .GetMethod("AlternateApproach", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(trip, [_safety, Vector(4.5f, 1, .5f), Vector(4.5f, 1, .5f)]);

        internal bool RouteTo(float x, float z) => (bool)_safety.GetType().GetMethod("SafeRoute")!
            .Invoke(_safety, [Vector(1.5f, 1, 1.5f), Vector(x, 1, z), false])!;

        internal int ChosenCell(object? history = null)
        {
            Assert.Equal("None", Reason(1.5f, history, out var target));
            return (int)target!.GetType().GetProperty("CellIndex")!.GetValue(target)!;
        }

        internal object Sprayed(long age = 1)
        {
            var history = New("FireResponse.WardenApproaches");
            history.GetType().GetMethod("RecordSpray")!.Invoke(history, [FireIndex, -age]);
            return history;
        }

        internal object FailedApproach(object target)
        {
            var history = New("FireResponse.WardenApproaches");
            var position = target.GetType().GetProperty("Approach")!.GetValue(target)!;
            history.GetType().GetMethod("Reject")!.Invoke(history, [position, 0L]);
            return history;
        }

        internal bool StillBlocked(object history, object target, long revision) =>
            (bool)history.GetType().GetMethod("Avoid")!.Invoke(history,
                [target.GetType().GetProperty("Approach")!.GetValue(target), revision])!;

        internal int Alarm(float stationX, int range)
        {
            var find = _selector.GetType().GetMethod("TryFindFireInRange", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] args = [Vector(stationX, 1, 4.5f), range, -1];
            bool found = (bool)find.Invoke(_selector, args)!;
            int index = (int)args[2]!;
            Assert.Equal(index >= 0, found);
            return index;
        }

        internal string Reason(float stationX) => Reason(stationX, null, out _);

        internal string Reason(float stationX, object? history, out object? target)
        {
            var find = _selector.GetType().GetMethod("FindTarget", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object?[] args = [Vector(1.5f, 1, 1.5f), Vector(stationX, 1, 4.5f), 20, null, history];
            var result = find.Invoke(_selector, args)!.ToString()!;
            target = args[3];
            return result;
        }
        internal bool Find(out object? target)
        {
            var start = Vector(1.5f, 1, 1.5f);
            object?[] args = [start, start, null];
            var found = (bool)_selector.GetType().GetMethod("TryFindTarget")!.Invoke(_selector, args)!;
            target = args[2];
            return found;
        }
        internal bool InReach(float x, float y, float z)
        {
            var type = _selector.GetType();
            object?[] args = [FireIndex, null];
            Assert.True((bool)type.GetMethod("TryCenter", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_selector, args)!);
            return (bool)type.GetMethod("InReach", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [args[1], Vector(x, y, z)])!;
        }
        internal float Coordinate(object vector, string name) => (float)vector.GetType().GetField(name)!.GetValue(vector)!;
        private Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        private Type Mod(string name) => _mod.GetType("Wildfire.Timberborn." + name)!;
        private object New(string name, params object?[] args) => Activator.CreateInstance(Mod(name), args)!;
        private object Vector(float x, float y, float z) => Activator.CreateInstance(
            _native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!, x, y, z)!;
        private static void Set(object owner, string field, object value) => owner.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(owner, value);
    }
}
