namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    [Fact]
    public void APartialPageStopsAtTheCutawayEvenWhenTheNextCellIsDenser()
    {
        var grid = new FireGrid(101, 51, 13);
        var source = QuietField(grid);
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        int hidden = grid.ToIndex(0, 0, 1);
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 3 };
        source.TransportFields[hidden - 1] = smoke.Pack();
        source.TransportFields[hidden] = (smoke with { Smoke = 7 }).Pack();
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out _, out var transport));
        var plume = new FieldColumns();
        plume.SampleAir(grid, transport, 0, (_, _, _) => false, FieldLayer.Smoke);
        Assert.Equal(3, plume.Peak);
        Assert.Equal(hidden - 1, plume.PeakCellIndex);
        plume.SampleAir(grid, transport, 1, (_, _, _) => false, FieldLayer.Smoke);
        Assert.Equal(7, plume.Peak);
        Assert.Equal(hidden, plume.PeakCellIndex);
    }

    [Fact]
    public void AChimneyPlumeCopiesOnlyChangedPagesAndKeepsEarlierReadings()
    {
        var source = LargeQuietField();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        IReadOnlyList<uint> Read(out long bytes)
        {
            step.StageSettledField(backend, 5);
            long start = GC.GetAllocatedBytesForCurrentThread();
            bool ready = step.TryObserveSettledField(backend, out _, out var air);
            bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.True(ready);
            return air;
        }

        var clear = Read(out _);
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 3 };
        source.TransportFields[4095] = smoke.Pack();
        var first = Read(out long allocated);
        // Allow several pages of overhead but never a full transport clone.
        Assert.True(allocated < source.TransportFields.Length * sizeof(uint) / 2, $"Allocated {allocated} bytes");
        Assert.Same(first, Read(out _));

        var tainted = (smoke with { SmokeContamination = 5 }).Pack();
        source.TransportFields[4096] = tainted;
        source.TransportFields[^1] = (smoke with { Smoke = 6 }).Pack();
        var second = Read(out _);
        Array.Clear(source.TransportFields);
        var gone = Read(out _);

        Assert.Equal(0u, clear[4095]);
        Assert.Equal(smoke.Pack(), first[4095]);
        Assert.Equal(0u, first[4096] | first[^1]);
        Assert.Equal(tainted, second[4096]);
        Assert.Equal(0u, gone[4095] | gone[4096] | gone[^1]);
        var plume = new FieldColumns();
        var toxic = new FieldColumns();
        plume.SampleAir(source.Grid, second, 0, (_, _, _) => false, toxic);
        Assert.Equal(6, plume.Peak);
        Assert.Equal(second.Count - 1, plume.PeakCellIndex);
        Assert.Equal(4096, toxic.PeakCellIndex);
        Assert.Equal(5, toxic.Peak);
        Assert.Equal(3, toxic.Readings.Single().Smoke);
    }

    private sealed class MovingSmoke(FireSimSnapshot source) : Backend(source), IFireSimFieldDeltaBackend
    {
        private readonly uint[] _air = source.TransportFields;
        public bool ReportsTransport => true;
        public bool ReportsInputs => false;
        public int Index;

        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
        {
            uint next = (WildfireTransportFieldState.Empty with { Smoke = 3 }).Pack();
            patch.Apply(Index, 0, next << 16, 0, 0);
            _air[Index] = next;
            return [];
        }
    }

    [Fact]
    public void AOneStepPatchCannotHideSkippedSmokeOrAnIndependentReadAtTheSameTick()
    {
        var source = LargeQuietField();
        source.TransportFields[0] = (WildfireTransportFieldState.Empty with { Smoke = 1 }).Pack();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new MovingSmoke(source);
        void Move(int index)
        {
            backend.Index = index;
            step.PlanSettledField(backend, s => s.Tick);
            step.Tick(backend);
            step.StageSettledField(backend, 5);
        }
        IReadOnlyList<uint> Observe()
        {
            Assert.True(step.TryObserveSettledField(backend, out _, out var air));
            Assert.Equal(source.TransportFields, air);
            return air;
        }

        step.StageSettledField(backend, 5);
        var clear = Observe();
        Move(4095);
        var first = Observe();
        Assert.Same(first, Observe());
        Move(4096);
        Move(source.Grid.CellCount - 1);
        var third = Observe();
        Assert.Equal(1, backend.Captures);
        Move(8192);
        source.TransportFields[4095] = 0;
        step.StageSettledField(backend, 5);
        var fresh = Observe();
        Assert.Equal(2, backend.Captures);
        Assert.Equal(0u, clear[4095] | first[4096] | third[8192] | fresh[4095]);
        Assert.NotEqual(0u, third[4095]);
    }
}
