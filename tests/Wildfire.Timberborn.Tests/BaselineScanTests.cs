using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class BaselineScanTests
{
    [Theory]
    [InlineData(0, 0, 65536)]
    [InlineData(0, 1, 65537)]
    [InlineData(635, 1, 635)]
    [InlineData(65536, 1, 65536)]
    public void OnlyVerifiedPrefixSurvivesIntoExactPlan(int changedCell, int extraSlices, int expected)
    {
        var grid = new FireGrid(65537, 1, 1);
        var registry = new TimberbornNativeMaterialRegistry(grid, changedCell == 0 ? [] : [changedCell]);
        var source = new Backend(grid);
        var coordinator = new FireSimStepCoordinator(grid.CellCount, 1);
        var scan = new TimberbornBaselineScan();
        coordinator.StageSettledField(source, 5);
        for (int i = 0; i <= extraSlices; i++)
        {
            var key = coordinator.PeekSettledMaterial(source, out var cells, out var companion, out var targets);
            scan.Advance(key!, registry, cells, companion, targets);
        }
        coordinator.PlanSettledField(source, snapshot =>
        {
            Assert.Equal(expected, scan.CheckedPrefix(snapshot, registry));
            Assert.Equal(0, scan.CheckedPrefix(snapshot with { }, registry));
            Assert.Equal(0, scan.CheckedPrefix(snapshot, new(grid, [])));
            registry.Reconcile([], []);
            Assert.Equal(0, scan.CheckedPrefix(snapshot, registry));
            return true;
        });
        Assert.Equal(1, source.Reads);
    }

    private sealed class Backend(FireGrid grid) : IFireSimSnapshotBackend
    {
        internal int Reads { get; private set; }
        public FireGrid SnapshotGrid => grid;
        public FireSimParameters SnapshotParameters => FireSimParameters.Default;
        public uint SnapshotSeed => 17;
        public FireSimSnapshotBuffers ReadSnapshotBuffers()
        {
            Reads++;
            int n = grid.CellCount;
            return new(new ushort[n], new uint[n], new uint[n], new uint[n], new uint[n]);
        }
        public void ResetDeltaCounter(uint tick) => throw new NotSupportedException();
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => throw new NotSupportedException();
        public void Simulate(uint tick) => throw new NotSupportedException();
        public CellDelta[] ReadDeltas(uint tick) => throw new NotSupportedException();
        public void SwapBuffers(uint tick) => throw new NotSupportedException();
    }
}
