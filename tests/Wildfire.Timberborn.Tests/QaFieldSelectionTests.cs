using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class QaFieldSelectionTests
{
    private static readonly FireGrid Grid = new(6, 5, 2);

    [Fact]
    public void ExposureCommandReadsTheMovingPopulationAndKeepsTheFirstNeighborhoodIntact()
    {
        var positions = new Positions(new("z", 2, 3, 1), new("b", 0, 0, 1), new("a", 2, 2, 2));

        var first = TimberbornBeaverFieldExposureQaTarget.Select(Grid, positions);
        positions.Current = [new("b", 5, 4, 0)];
        var next = TimberbornBeaverFieldExposureQaTarget.Select(Grid, positions);

        Assert.Equal("b", first.Beaver?.BeaverId);
        Assert.Equal(2, first.SampledBeaverCount);
        Assert.Equal(30, first.CellIndex);
        Assert.Equal([30, 36, 31, 37], first.CellIndices);
        Assert.Equal(1, next.SampledBeaverCount);
        Assert.Equal(29, next.CellIndex);
        Assert.Equal([22, 28, 23, 29], next.CellIndices);
    }

    [Fact]
    public void EmptyNeighborhoodsAreDistinctFromMissingPositionData()
    {
        var positions = new Positions(new TimberbornBeaverPositionSample("a", 2, 1, -1));

        var target = TimberbornBeaverFieldExposureQaTarget.Select(Grid, positions);

        Assert.Null(target.Beaver);
        Assert.Equal("no_sampled_beaver_candidate_cells", target.UnavailableReason);
        Assert.Equal(0, target.SkippedNoPositionApiCount);
        Assert.Empty(target.CellIndices);
    }

    [Fact]
    public void EqualIdentifiersBreakTiesByFirstCellInGridOrder()
    {
        var positions = new Positions(new("a", 4, 3, 1), new("a", 2, 2, 0));

        var selected = TimberbornBeaverFieldExposureQaTarget.Select(Grid, positions);

        Assert.Equal(new TimberbornBeaverPositionSample("a", 2, 2, 0), selected.Beaver);
        Assert.Equal(14, selected.CellIndex);
        Assert.Equal(2, selected.SampledBeaverCount);
        Assert.Equal(9, selected.CellIndices.Count);
    }

    [Fact]
    public void ExposureSelectionIsIndependentOfRegistryOrder()
    {
        var a = new TimberbornBeaverPositionSample("beaver-a", 2, 2, 1);
        var b = new TimberbornBeaverPositionSample("beaver-b", 3, 3, 1);
        foreach (var residents in new[] { new Positions(b, a), new Positions(a, b) })
        {
            var target = TimberbornBeaverFieldExposureQaTarget.Select(Grid, residents);
            Assert.Equal(a, target.Beaver);
            Assert.Equal(Grid.ToIndex(2, 2, 1), target.CellIndex);
            Assert.Equal(9, target.CellIndices.Count);
            Assert.Equal(2, target.SampledBeaverCount);
            Assert.Equal(0, target.SkippedNoPositionApiCount);
        }
    }

    [Fact]
    public void MissingPositionsPreserveTheReasonAndCount()
    {
        var target = TimberbornBeaverFieldExposureQaTarget.Select(Grid, new MissingPositions());

        Assert.Null(target.Beaver);
        Assert.Equal("position_missing", target.UnavailableReason);
        Assert.Equal(1, target.SkippedNoPositionApiCount);
        Assert.Null(target.CellIndex);
    }

    [Fact]
    public void TreeSelectionFindsTheLowestImportedTreeCellWithinTheFootprint()
    {
        var top = new TimberbornImportedFieldTarget(37, 1, 1, 1, WildfireMaterialClass.Tree, 4, 0);
        var trunk = top with { CellIndex = 7, Z = 0 };
        var other = trunk with { CellIndex = 1, Y = 0, CompanionTargetId = 5 };
        var crop = trunk with { CellIndex = 6, X = 0, MaterialClass = WildfireMaterialClass.Crop };

        var target = TimberbornSelectedTreeTargetProvider.ResolveSelectedTree(
            [37, 7, 6], [other, crop, top, trunk]);

        Assert.Equal(trunk, target);
    }

    [Fact]
    public void TreeSelectionRejectsUnverifiedCellsInRestoredWorlds()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            TimberbornSelectedTreeTargetProvider.ResolveSelectedTree([7, 37], []));

        Assert.Contains("did not resolve to an imported tree cell", error.Message);
    }

    private sealed class MissingPositions : ITimberbornBeaverPositionProvider
    {
        public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid) =>
            TimberbornBeaverPositionSnapshot.Unavailable("position_missing");
    }

    private sealed class Positions(params TimberbornBeaverPositionSample[] residents) : ITimberbornBeaverPositionProvider
    {
        internal TimberbornBeaverPositionSample[] Current { get; set; } = residents;

        public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid) =>
            TimberbornBeaverPositionSnapshot.Available(Current);
    }
}
