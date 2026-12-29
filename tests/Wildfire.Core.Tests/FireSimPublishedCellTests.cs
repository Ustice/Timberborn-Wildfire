namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class HotSpots(FireSimSnapshot source) : Backend(source), IFireSimFieldDeltaBackend
    {
        private readonly ushort[] _cells = source.Cells;
        public bool ReportsTransport => true;
        public bool ReportsInputs => false;
        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
        {
            foreach (var delta in Deltas)
            {
                int i = delta.CellIndex;
                patch.Apply(i, _cells[i], delta.NewCell, 0, 0);
                _cells[i] = delta.NewCell;
            }
            return Deltas;
        }
    }

    [Fact]
    public void ActiveTransferPublishesChangedFuelEvenWithoutADeltaOnThatPage()
    {
        var tree = Quiet();
        var source = LargeQuietField() with { MaterialAuthority = tree.MaterialAuthority };
        tree.Cells.CopyTo(source.Cells, 0);
        tree.TargetIds.CopyTo(source.TargetIds, 0);
        tree.SlotIds.CopyTo(source.SlotIds, 0);
        source.Cells[^1] = PackedCell.SetHeat(0, 5);
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ActiveTransfer(source) { TransferOnly = true };
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var before, out var air));
        var prior = step.PeekSettledMaterial(backend, out _, out _, out _);

        step.PlanSettledField(backend, s => s.Tick);
        step.TryHandoffMaterial(backend, RemoveWetTree(), receipt => Assert.True(receipt.Accepted));
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var after, out var sameAir));
        var changed = step.PeekSettledMaterial(backend, out _, out _, out _);
        Assert.NotNull(prior);
        Assert.False(changed!.SharesBaselineWith(prior));
        Assert.Equal(1, backend.Captures);
        Assert.Same(air, sameAir);
        Assert.Equal(tree.Cells[0], before[0]);
        Assert.Equal((ushort)FireSimBaselineDefinition.Water.PackedMaterial, after[0]);
    }

    [Fact]
    public void ALocalFireCopiesOnlyTouchedPagesAndScansAcrossTheCutaway()
    {
        var source = QuietField(new(101, 51, 13));
        int hidden = source.Grid.ToIndex(0, 0, 1);
        int last = source.Cells.Length - 1;
        source.Cells[last] = PackedCell.SetHeat(0, 3);
        var step = new FireSimStepCoordinator(source, 16);
        var backend = new HotSpots(source);
        void Advance(params CellDelta[] changes)
        {
            backend.Deltas = changes;
            step.PlanSettledField(backend, s => s.Tick);
            step.Tick(backend);
            step.StageSettledField(backend, 5);
        }
        IReadOnlyList<ushort> Read()
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            bool ready = step.TryObserveSettledField(backend, out var cells, out _);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.True(ready);
            Assert.True(bytes < source.Cells.Length * sizeof(ushort) / 2, $"Allocated {bytes} bytes");
            Assert.Equal(source.Cells, cells);
            return cells;
        }

        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var initial, out var air));
        var flame = PackedCell.Pack(1, 6, 1, 0, 0, 2);
        var spent = PackedCell.SetFuel(flame, 0);
        Advance(new(4095, 0, spent), new(4096, 0, flame), new(hidden - 1, 0, PackedCell.SetHeat(0, 7)),
            new(hidden, 0, PackedCell.SetHeat(0, 9)), new(last, source.Cells[last], flame));
        var burning = Read();
        Assert.True(step.TryObserveSettledField(backend, out var again, out var sameAir));
        Assert.Same(air, sameAir);
        Assert.Same(burning, again);
        Assert.Equal(-1, PackedCell.FindBurningFuel(initial));
        Assert.Equal(4096, PackedCell.FindBurningFuel(burning));
        Assert.Equal(last, PackedCell.FindBurningFuel(burning, 4097));
        Assert.Equal(-1, PackedCell.FindBurningFuel(burning, last + 1));
        var columns = new FieldColumns();
        var markers = new FieldColumns();
        columns.SampleHeat(source.Grid, burning, 0, (_, _, _) => false, markers);
        Assert.Equal(4096, markers.PeakCellIndex);
        Assert.Equal(hidden - 1, columns.PeakCellIndex);
        columns.SampleHeat(source.Grid, burning, 1, (_, _, _) => false, markers);
        Assert.Equal(4096, markers.PeakCellIndex);
        Assert.Equal(hidden, columns.PeakCellIndex);
        columns.SampleHeat(source.Grid, burning, int.MaxValue, (_, _, _) => false, markers);
        Assert.Equal(last, markers.PeakCellIndex);

        Advance(new CellDelta(4096, flame, 0));
        Advance(new CellDelta(last, flame, 0));
        Assert.Equal(-1, PackedCell.FindBurningFuel(Read()));
        Assert.Equal(flame, burning[4096]);
        Assert.Equal(flame, burning[last]);
        source.Cells[1] = flame;
        step.StageSettledField(backend, 5);
        Assert.Equal(1, PackedCell.FindBurningFuel(Read()));
    }
}
