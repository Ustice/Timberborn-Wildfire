namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class WetnessBackend(FireSimSnapshot source) : Backend(source), IFireSimColdEditBackend
    {
        public List<(uint Tick, int Count)> Updates { get; } = [];
        public void CompleteColdEdit(uint tick, int count, int materials) => Updates.Add((tick, count));
    }

    private sealed class WetnessListener : IFireSimListener
    {
        public List<CellDelta> Received { get; } = [];
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas) => Received.AddRange(deltas.ToArray());
    }

    [Fact]
    public void FloodAndDryingUseRealReceiptsAndKeepTheNextPlanningReadCold()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new WetnessBackend(source) { FailingStage = "simulate" };
        var listener = new WetnessListener();
        using var subscription = step.Subscribe(listener);
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var original, out var air));
        var before = step.PeekSettledMaterial(backend, out _, out _, out _);
        var key = step.PlanSettledField(backend, _ => step.PlanningSequence);
        step.RegisterChange(new(1, SetWater: 1));
        step.RegisterChange(new(0, SetWater: 3));
        ushort wet = PackedCell.SetWater(source.Cells[0], 3);
        ushort dry = PackedCell.SetWater(source.Cells[1], 1);
        backend.Deltas = [new(1, source.Cells[1], dry), new(0, source.Cells[0], wet, 2, 21)];
        var result = step.Tick(backend);
        Assert.Same(backend.Deltas, result.Deltas);
        Assert.Equal(backend.Deltas, listener.Received);
        Assert.Equal((5u, 2), Assert.Single(backend.Updates));
        Assert.Empty(backend.Rested);
        Assert.Equal(0, step.PendingChangeCount);
        Assert.Equal(2, backend.Applied.Length);
        Assert.Empty(step.StageSettledField(backend, 1));
        Assert.True(step.TryObserveSettledField(backend, out var flooded, out var unchangedAir));
        var changed = step.PeekSettledMaterial(backend, out _, out _, out _);
        Assert.NotNull(before);
        Assert.False(changed!.SharesPlanesWith(before));
        Assert.NotSame(original, flooded);
        Assert.Equal(source.Cells, original);
        Assert.Equal([wet, dry], flooded);
        Assert.Same(air, unchangedAir);
        step.PlanSettledField(backend, state =>
        {
            Assert.NotNull(step.PlanningSequence);
            Assert.NotSame(key, step.PlanningSequence);
            Assert.True(step.PlanningSequence.SharesTransportWith(key));
            FireSimSnapshotInspection.RequireUnchanged(source with { Tick = 5, Cells = [wet, dry] }, state);
            return 0;
        });
        Assert.Empty(step.Tick(backend).Deltas);
        Assert.Equal(6u, Assert.Single(backend.Rested));
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var resting, out var restingAir));
        var later = step.PeekSettledMaterial(backend, out _, out _, out _);
        Assert.True(later!.SharesPlanesWith(changed));
        Assert.False(later.SharesPlanesWith(before));
        Assert.Same(flooded, resting);
        Assert.Same(air, restingAir);
        Assert.Equal(1, backend.Captures);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    [InlineData("target")]
    [InlineData("slot")]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("index")]
    public void InexactWetnessReceiptsCannotPublishOrReplayTheInput(string mismatch)
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var delta = new CellDelta(0, source.Cells[0], PackedCell.SetWater(source.Cells[0], 3), 2, 21);
        var backend = new WetnessBackend(source);
        backend.Deltas = mismatch switch
        {
            "missing" => [],
            "extra" => [delta, delta],
            "target" => [delta with { TargetId = 3 }],
            "slot" => [delta with { SlotId = 23 }],
            "before" => [delta with { OldCell = 0 }],
            "after" => [delta with { NewCell = 0 }],
            _ => [delta with { CellIndex = 1 }]
        };
        var listener = new WetnessListener();
        using var subscription = step.Subscribe(listener);
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, state => state.Tick);
        step.RegisterChange(new(0, SetWater: 3));
        var failure = Assert.Throws<FireSimStepInputException>(() => step.Tick(backend));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.Empty(backend.Updates);
        Assert.Empty(listener.Received);
        Assert.Equal(0, step.PendingChangeCount);
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("duplicate")]
    [InlineData("mixed")]
    [InlineData("noop")]
    [InlineData("legacy")]
    [InlineData("save")]
    [InlineData("heat")]
    [InlineData("smoke")]
    [InlineData("paid")]
    public void AmbiguousOrActiveWetnessUsesTheFullStep(string mode)
    {
        var source = Quiet();
        if (mode == "heat") source.Cells[0] = PackedCell.SetHeat(source.Cells[0], 1);
        if (mode == "smoke") source.TransportFields[1] = 1u << 3;
        var step = new FireSimStepCoordinator(source, mode == "partial" ? 1 : 2);
        Backend backend = mode == "legacy" ? new Backend(source) : new WetnessBackend(source);
        backend.FailingStage = "simulate";
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, state => state.Tick);
        step.RegisterChange(new(0, SetWater: (byte)(mode == "noop" ? 0 : 3)));
        if (mode == "mixed") step.RegisterChange(new(1, SetWater: 0, AddHeat: 1));
        if (mode == "partial") step.RegisterChange(new(1, SetWater: 1));
        if (mode == "duplicate") step.RegisterChange(new(0, SetWater: 1));
        if (mode == "save") step.CaptureSnapshot(backend);
        var failure = Assert.Throws<FireSimStepInputException>(() =>
        {
            if (mode == "paid") step.TryTickWithInput(backend, new(1, SetWater: 0), () => Assert.Fail());
            else step.Tick(backend);
        });
        Assert.Equal("simulate", failure.InnerException!.Message);
    }
}
