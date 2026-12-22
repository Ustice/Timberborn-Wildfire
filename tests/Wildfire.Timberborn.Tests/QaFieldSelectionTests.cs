using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class QaFieldSelectionTests
{
    private static readonly FireGrid Grid = new(6, 5, 2);

    [Fact]
    public void ExposureCommandReadsTheMovingPopulationAndKeepsTheFirstNeighborhoodIntact()
    {
        var positions = new Positions(new("z", 2, 3, 1), new("b", 0, 0, 1), new("a", 2, 2, 2));
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            positions, NullTimberbornGpuVisualFieldSurface.Instance, NullTimberbornFireLogSink.Instance);

        var first = telemetry.SelectQaStimulusTarget(Grid);
        positions.Current = [new("b", 5, 4, 0)];
        var next = telemetry.SelectQaStimulusTarget(Grid);

        Assert.Equal("b", first.BeaverId);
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
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            new Positions(new TimberbornBeaverPositionSample("a", 2, 1, -1)),
            NullTimberbornGpuVisualFieldSurface.Instance, NullTimberbornFireLogSink.Instance);

        var target = telemetry.SelectQaStimulusTarget(Grid);

        Assert.False(target.IsAvailable);
        Assert.Equal("no_sampled_beaver_candidate_cells", target.UnavailableReason);
        Assert.Equal(0, target.SkippedNoPositionApiCount);
        Assert.Empty(target.CellIndices);
    }

    [Fact]
    public void EqualIdentifiersBreakTiesByFirstCellInGridOrder()
    {
        var positions = new Positions(new("a", 4, 3, 1), new("a", 2, 2, 0));
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            positions, NullTimberbornGpuVisualFieldSurface.Instance, NullTimberbornFireLogSink.Instance);

        var selected = telemetry.SelectQaStimulusTarget(Grid);

        Assert.Equal(14, selected.CellIndex);
        Assert.Equal(2, selected.SampledBeaverCount);
        Assert.Equal(9, selected.CellIndices.Count);
    }

    private sealed class Positions(params TimberbornBeaverPositionSample[] residents) : ITimberbornBeaverPositionProvider
    {
        internal TimberbornBeaverPositionSample[] Current { get; set; } = residents;

        public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid) =>
            TimberbornBeaverPositionSnapshot.Available(Current);
    }
}
