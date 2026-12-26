using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Tests;

public sealed class AshGatheringAreaTests
{
    private static TimberbornAshFieldEntry Candidate(int cell, WildfireAshQuality quality = WildfireAshQuality.Fertile) =>
        new(cell, quality, 1, TimberbornAshSourceKind.Tree, 1, 1, TimberbornAshFieldEntry.CurrentPersistenceVersion);

    private static NearbyAsh? Read(AshGatheringArea area, TimberbornAshFieldEntry entry, ReadOnlyHashSet<Vector3Int> tiles)
    {
        var search = new AshGatheringArea.Search(area, tiles, new() { [entry.CellIndex] = entry },
            new(WildfireAshQuality.None, true, true));
        return search.TryNext(out _, out var deposit, out _) ? deposit : null;
    }

    [Fact]
    public void FlagCenterUsesTheUpperMiddleOccupiedTileInGridOrder()
    {
        Assert.Null(GathererFootprint.MiddleTile([]));
        Vector3Int only = new(1, 7, 2);
        Assert.Equal(only, GathererFootprint.MiddleTile([only]));

        Vector3Int[] tiles = [new(3, 2, 1), new(3, 0, 3), new(4, 0, 0), new(3, 2, 2), new(2, 5, 0), new(3, 2, 0)];
        Assert.Equal(new Vector3Int(3, 2, 1), GathererFootprint.MiddleTile(tiles));
        Assert.Equal(new Vector3Int(3, 2, 1), GathererFootprint.MiddleTile(tiles.Reverse()));
        Assert.Equal(new Vector3Int(3, 2, 0), GathererFootprint.MiddleTile(tiles.Where(t => t.x != 4)));
    }

    [Fact]
    public void HoverFindsLooseAshOnThePickedLevelWithoutReadingTransport()
    {
        var grid = new FireGrid(2, 1, 3);
        var ash = new TimberbornAshFieldService();
        var soil = Candidate(0) with { SourceKind = TimberbornAshSourceKind.WorkedSoil };
        ash.RestoreSnapshot(1, new(TimberbornAshFieldEntry.CurrentPersistenceVersion, [
            soil, Candidate(1) with { IsActiveSource = true },
            Candidate(2, WildfireAshQuality.Tainted), soil with { CellIndex = 3, Strength = 2 }
        ]));
        Assert.False(ash.HasLooseAsh(grid, new(0, 0, 0)));
        Assert.False(ash.HasLooseAsh(grid, new(1, 0, 0)));
        Assert.True(ash.HasLooseAsh(grid, new(0, 0, 1)));
        Assert.True(ash.HasLooseAsh(grid, new(1, 0, 1)));
        Assert.False(ash.HasLooseAsh(grid, new(0, 0, 2)));
        Assert.False(ash.HasLooseAsh(grid, new(2, 0, 0)));
        Assert.False(ash.HasLooseAsh(grid, new(-1, 0, 0)));
        ash.Clear();
        Assert.False(ash.HasLooseAsh(grid, new(0, 0, 1)));
    }

    [Fact]
    public void InspectOnlyLooseUnitsOnTheClickedLevel()
    {
        uint one = (WildfireTransportFieldState.Empty with { Ash = 1 }).Pack();
        uint three = (WildfireTransportFieldState.Empty with { Ash = 3 }).Pack();
        var soil = Candidate(0) with { SourceKind = TimberbornAshSourceKind.WorkedSoil };
        var lower = new AshGatheringArea(new(1, 1, 2), 0, 0, 0, new[] { one, three });
        Assert.Null(lower.AtCenter(soil));
        Assert.Null(lower.AtCenter(Candidate(1)));
        var upper = lower with { Z = 1 };
        Assert.Equal(new NearbyAsh(1, 0, 2, 0), upper.AtCenter(soil with { CellIndex = 1 }));
        Assert.Equal(new NearbyAsh(1, 0, 3, 0), upper.AtCenter(Candidate(1)));
        Assert.Null(upper.AtCenter(Candidate(1, WildfireAshQuality.Tainted)));
    }

    [Fact]
    public void IdenticalOutlinesIncludeTheSameAshRegardlessOfFlagPosition()
    {
        var grid = new FireGrid(23, 3, 2);
        uint clean = (WildfireTransportFieldState.Empty with { Ash = 3 }).Pack();
        var a = new AshGatheringArea(grid, 1, 1, 0, Enumerable.Repeat(clean, grid.CellCount).ToArray());
        var b = a with { X = 6 };
        var tiles = new HashSet<Vector3Int> { new(21, 1, 0) }.AsReadOnlyHashSet();
        var far = Candidate(grid.ToIndex(21, 1, 0));
        Assert.Equal(400, Read(a, far, tiles)?.DistanceSquared);
        Assert.Equal(225, Read(b, far, tiles)?.DistanceSquared);
        Assert.Equal((byte)3, Read(a, far, tiles)?.Strength);
        Assert.Equal((byte)3, Read(b, far, tiles)?.Strength);
        Assert.Null(Read(a, Candidate(grid.ToIndex(2, 1, 0)), tiles));
        Assert.Null(Read(a, Candidate(grid.ToIndex(21, 1, 1)), tiles));
        Assert.Null(Read(a, Candidate(-1), tiles));
    }

    [Fact]
    public void SelectedPileTracksFreshFalloutBeforeGatherersCanCollectIt()
    {
        var clean = WildfireTransportFieldState.Empty with { Ash = 1 };
        uint[] transport = [clean.Pack()];
        var site = new AshGatheringArea(new(1, 1, 1), 0, 0, 0, transport);
        var tiles = new HashSet<Vector3Int> { new(0, 0, 0) }.AsReadOnlyHashSet();
        Assert.Equal(new NearbyAsh(0, 0, 1, 0), site.AtCenter(Candidate(0)));

        var tainted = Candidate(0, WildfireAshQuality.Tainted);
        var fallout = clean with { AshContamination = 5 };
        transport[0] = (fallout with { Source = true }).Pack();
        Assert.Equal(new NearbyAsh(0, 0, 1, 5), site.AtCenter(tainted with { IsActiveSource = true }));
        Assert.Null(Read(site, tainted, tiles));

        transport[0] = fallout.Pack();
        Assert.Equal(new NearbyAsh(0, 0, 1, 5), Read(site, tainted, tiles));
        transport[0] = 0;
        Assert.Null(site.AtCenter(tainted));
    }

    [Fact]
    public void StaleCandidatesCannotPointAtWashedOutActiveOrRegradedDeposits()
    {
        var state = WildfireTransportFieldState.Empty with { Ash = 2, AshContamination = 4 };
        uint[] transport = [0, state.Pack(), (state with { Source = true }).Pack(), 7u << 9];
        var tiles = Enumerable.Range(0, 4).Select(x => new Vector3Int(x, 0, 0)).ToHashSet().AsReadOnlyHashSet();
        var area = new AshGatheringArea(new(4, 1, 1), 0, 0, 0, transport);
        Assert.Null(Read(area, Candidate(0), tiles));
        Assert.Null(Read(area, Candidate(1), tiles));
        Assert.Null(Read(area, Candidate(2, WildfireAshQuality.Tainted), tiles));
        Assert.Null(Read(area, Candidate(3), tiles));
        Assert.Equal(new NearbyAsh(1, 1, 2, 4), Read(area, Candidate(1, WildfireAshQuality.Tainted), tiles));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SearchSkipsInvalidIndicesAndMissingTransportBeforeReturningAnElevatedTile(bool dense)
    {
        var grid = new FireGrid(4, 3, 2);
        var target = new Vector3Int(3, 1, 1);
        int index = grid.ToIndex(target.x, target.y, target.z);
        uint[] transport = new uint[index + 1];
        transport[index] = (WildfireTransportFieldState.Empty with { Ash = 2 }).Pack();
        var tiles = new HashSet<Vector3Int> { new(3, 2, 1), target, new(0, 0, 0), new(1, 0, 0), new(2, 0, 0) };
        var entries = new[] { -1, grid.CellCount, grid.CellCount - 1, index }.ToDictionary(i => i, i => Candidate(i));
        // A stale key must not send a worker to the wrong level.
        if (dense) entries.Add(0, Candidate(index));
        var search = new AshGatheringArea.Search(new(grid, 2, 0, 0, transport), tiles.AsReadOnlyHashSet(), entries,
            new(WildfireAshQuality.None, true, false));

        Assert.True(search.TryNext(out var entry, out var deposit, out var tile));
        Assert.Equal(index, entry.CellIndex);
        Assert.Equal(target, tile);
        Assert.Equal(new NearbyAsh(index, 3, 2, 0), deposit);
        Assert.False(search.TryNext(out _, out _, out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemoteAshCannotChangeCountsGradeOrLocatorOrder(bool dense)
    {
        var grid = new FireGrid(8, 3, 2);
        var clean = WildfireTransportFieldState.Empty with { Ash = 3 };
        var transport = Enumerable.Repeat(clean.Pack(), grid.CellCount).ToArray();
        var area = new AshGatheringArea(grid, 2, 0, 0, transport);
        var tiles = new HashSet<Vector3Int>
        {
            new(3, 0, 0), new(1, 0, 0), new(2, 0, 1), new(4, 0, 0), new(5, 0, 0), new(6, 0, 0),
            new(-1, 1, 0), new(8, 0, 0), new(0, 3, 0), new(0, 0, -1), new(1, 0, 2)
        }.AsReadOnlyHashSet();
        int upper = grid.ToIndex(2, 0, 1);
        var entries = new[] { 1, 2, 3, 4, 5, 6, upper }.ToDictionary(i => i, i => Candidate(i));
        if (dense)
            for (int i = 7; i < upper; i++) entries.Add(i, Candidate(i));
        entries[upper] = Candidate(upper, WildfireAshQuality.Tainted);
        transport[upper] = (clean with { Ash = 2, AshContamination = 4 }).Pack();
        transport[4] = 0;
        transport[5] = (clean with { Source = true }).Pack();
        transport[6] = transport[upper];

        var survey = new AshSurvey(new NearbyAsh(1, 1, 3, 0));
        var all = new AshGatheringArea.Search(area, tiles, entries, new(WildfireAshQuality.None, true, true));
        while (all.TryNext(out var entry, out var deposit, out var tile))
        {
            Assert.True(tiles.Contains(tile));
            Assert.Equal(grid.FromIndex(entry.CellIndex), (tile.x, tile.y, tile.z));
            Assert.Equal(entry.CellIndex, deposit.Index);
            survey.Include(deposit, false, entry);
        }
        Assert.Equal((6, 2), (survey.Fertile, survey.Tainted));
        Assert.Equal(1, survey.NearestFertile?.Index);
        Assert.Equal(3, survey.Locate(WildfireAshQuality.Fertile)?.Index);

        var onlyTainted = new AshGatheringArea.Search(area, tiles, entries, new(WildfireAshQuality.Tainted, true, true));
        Assert.True(onlyTainted.TryNext(out var selected, out var site, out var elevated));
        Assert.Equal(new Vector3Int(2, 0, 1), elevated);
        Assert.Equal(upper, selected.CellIndex);
        Assert.Equal(new NearbyAsh(upper, 1, 2, 4), site);
        Assert.False(onlyTainted.TryNext(out _, out _, out _));
    }

    [Fact]
    public void CountUnitsAndLocateEachGradeWithoutTakingFertilizerFromLivingPlants()
    {
        AshSurvey survey = default;
        survey.Include(new(2, 1, 3, 0), true);
        survey.Include(new(7, 4, 2, 0), false);
        survey.Include(new(3, 4, 1, 0), false);
        survey.Include(new(8, 9, 2, 3), true);
        survey.Include(new(9, 6, 2, 7), false);
        Assert.Equal((3, 4, 3), (survey.Fertile, survey.Tainted, survey.Protected));
        Assert.Equal(3, survey.NearestFertile?.Index);
        Assert.Equal(9, survey.NearestTainted?.Index);
    }

    [Fact]
    public void ConsecutiveClicksFindFartherSitesEvenAfterWashoutAndWrapAtTheLast()
    {
        var close = new NearbyAsh(1, 2, 3, 0);
        var equalDistance = new NearbyAsh(7, 2, 1, 0);
        var far = new NearbyAsh(3, 9, 2, 0);
        var tainted = new NearbyAsh(2, 4, 2, 5);
        AshSurvey Read(NearbyAsh? previous, bool washedOut = false)
        {
            var survey = new AshSurvey(previous);
            survey.Include(far, false);
            survey.Include(tainted, true);
            survey.Include(new(5, 2, 3, 0), true);
            if (!washedOut) survey.Include(equalDistance, false);
            survey.Include(close, false);
            return survey;
        }
        var first = Read(null).Locate(WildfireAshQuality.Fertile);
        Assert.Equal(close, first);
        Assert.Equal(equalDistance, Read(first).Locate(WildfireAshQuality.Fertile));
        Assert.Equal(far, Read(equalDistance, washedOut: true).Locate(WildfireAshQuality.Fertile));
        Assert.Equal(close, Read(far).Locate(WildfireAshQuality.Fertile));
        Assert.Equal(tainted, Read(first).Locate(WildfireAshQuality.Tainted));
        Assert.Equal(close, Read(tainted).Locate(WildfireAshQuality.Fertile));
        Assert.Equal(6, Read(first).Fertile);
        Assert.True(Read(first).MoreFertile);
        Assert.False(Read(tainted).MoreTainted);
    }

    [Fact]
    public void LocatorTracksTheSameLooseDepositWhileItsStrengthChanges()
    {
        var target = new NearbyAsh(11, 4, 2, 0);
        var survey = new AshSurvey(target);
        survey.Include(target with { Index = 12 }, false);
        survey.Include(target with { Contamination = 3 }, false);
        survey.Include(target, true);
        Assert.False(survey.Located);
        survey.Include(target with { Strength = 1 }, false);
        Assert.True(survey.Located);

        var tainted = new AshSurvey(target with { Contamination = 2 });
        tainted.Include(target with { Contamination = 3 }, true);
        Assert.True(tainted.Located);
    }

    [Fact]
    public void ASecondGathererCanTakeAnotherUnitButNotTheLastOne()
    {
        var trips = new AshTripSurvey();
        var unit = new NearbyAsh(9, 2, 1, 0);
        var walking = new AshHarvestCycle();
        walking.SelectDeposit(unit.Index, unit.Contamination);
        walking.Begin();
        trips.Include(walking);
        Assert.True(trips.Covered(unit));
        Assert.False(trips.Covered(unit with { Index = 10 }));
        Assert.False(trips.Covered(unit with { Contamination = 2 }));
        Assert.False(trips.Covered(unit with { Strength = 2 }));
        var waiting = new AshHarvestCycle();
        waiting.SelectDeposit(unit.Index, unit.Contamination);
        waiting.Restore((int)AshHarvestPhase.ReadyToCollect, 0);
        trips.Include(waiting);
        Assert.True(trips.Covered(unit with { Strength = 2 }));

        waiting.Received(1);
        walking.Finish();
        trips.Clear();
        trips.Include(waiting);
        trips.Include(walking);
        Assert.False(trips.Covered(unit));
    }
}
