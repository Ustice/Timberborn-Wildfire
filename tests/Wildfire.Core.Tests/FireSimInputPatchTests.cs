namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    // An older queued flood, transfer and paid water delivery all hit the same
    // tile. The next GPU record describes smoke alone on the incoming material.
    private sealed class OrderedEdits(FireSimSnapshot state, string? fault) : Backend(state),
        IFireSimFieldDeltaBackend, IFireSimMaterialHandoffBackend
    {
        private readonly ushort _tree = state.Cells[0];
        private readonly ushort _wet = PackedCell.SetWater(state.Cells[0], 1);
        private readonly ushort _pool = PackedCell.SetWater((ushort)FireSimBaselineDefinition.Water.PackedMaterial, 1);
        public bool ReportsTransport => true;
        public bool ReportsInputs => true;
        void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) { }
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => [2, 1, 1, uint.MaxValue];
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count) =>
            [0, 2, 21, _wet, 0, 0, 0, _pool, FireSimBaselineDefinition.Water.CompanionMaterial, 1];

        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
        {
            if (fault == "early") patch.Transfer(2);
            patch.Apply(0, _tree, _wet, 2, 21);
            if (fault == "absent") return [];
            patch.Transfer(fault == "token" ? 3u : 2u);
            if (fault == "twice") patch.Transfer(2);
            ushort filled = PackedCell.SetWater(_pool, 3);
            patch.Apply(0, _pool, filled, 0, 0);
            patch.Apply(0, filled, filled | (4u << 16), 0, 0);
            return [new(0, _tree, _wet, 2, 21), new(0, _pool, filled, 0, 0)];
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReplaysEditsAcrossTheTransferBeforePublishingBothCommits(bool beforePlan)
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new OrderedEdits(source, null);
        var flood = new FireSimChange(0, SetWater: 1);
        if (beforePlan) step.RegisterChange(flood);
        Assert.Equal(beforePlan ? 1 : 0, step.PlanSettledField(backend, field => field.PendingChanges.Length));
        if (!beforePlan) step.RegisterChange(flood);
        var commits = new List<string>();
        var result = step.TryHandoffWithInput(backend, RemoveWetTree(), new(0, AddWater: 2),
            _ => commits.Add("transfer"), () => commits.Add("water"));
        Assert.Equal(["transfer", "water"], commits);
        Assert.Equal(2, result!.Value.Deltas.Count);
        Assert.Equal(3, backend.Applied.Length);
        step.StageSettledField(backend, 1);
        Assert.Equal(1, backend.Captures);
        step.PlanSettledField(backend, field =>
        {
            Assert.Empty(field.PendingChanges);
            Assert.Equal(3, PackedCell.Water(field.Cells[0]));
            Assert.Equal(4u, field.TransportFields[0]);
            Assert.Equal(0u, field.TargetIds[0]);
            Assert.Equal(0u, field.SlotIds[0]);
            Assert.Equal(FireSimBaselineDefinition.Water.CompanionMaterial, field.CompanionFields[0]);
            return true;
        });
    }

    private sealed class OrderListener(Action notify) : IFireSimListener
    {
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas)
        {
            Assert.Equal(1, deltas.Length);
            notify();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NextOrdersDoNotEditTheCompletedFireOrPublishItEarly(bool invalidate)
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 1);
        var backend = new ChangedFields(source);
        step.PlanSettledField(backend, field => field.Tick);
        FireSimChange[] orders = [new(0, SetSmoke: 2), new(-1, AddHeat: 7), new(0, SetWater: 3)];
        using var subscription = step.Subscribe(new OrderListener(() =>
        {
            step.RegisterChange(orders[0]);
            step.RegisterChange(orders[1]);
        }));
        step.Tick(backend);
        step.RegisterChange(orders[2]);
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        Assert.False(step.TryBorrowSettledField(backend, step.CurrentTick, out _, out _));
        if (invalidate) step.InvalidateSettledField();
        Assert.Equal(2u, Assert.Single(step.StageSettledField(backend, 5)));
        Assert.Equal(invalidate ? 2 : 1, backend.Captures);
        step.PlanSettledField(backend, field =>
        {
            Assert.Equal(orders, field.PendingChanges);
            Assert.Equal(5u, field.TransportFields[0]);
            Assert.Equal(0, PackedCell.Water(field.Cells[0]));
            Assert.Null(step.PlanningSequence);
            return true;
        });
        Assert.Equal(orders, step.CaptureSnapshot(backend).PendingChanges);
        Assert.Equal(invalidate ? 3 : 2, backend.Captures);
    }

    [Fact]
    public void AQueuedInvalidIgnitionRejectsPublicationEvenWhenTheReplaySucceeded()
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ChangedFields(source);
        step.PlanSettledField(backend, field => field.Tick);
        using var subscription = step.Subscribe(new OrderListener(() =>
            step.RegisterChange(new(0, SetWater: 1, Ignite: true))));
        step.Tick(backend);
        Assert.Throws<ArgumentException>(() => step.StageSettledField(backend, 1));
        Assert.Equal(1, backend.Captures);
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        Assert.Throws<ArgumentException>(() => step.CaptureSnapshot(backend));
    }

    [Theory]
    [InlineData(-1, 1, 0)]
    [InlineData(1, 0, 1)]
    public void SkippedOrDeferredCommandsForceFreshPlanes(int secondCell, int ignored, int pending)
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 1);
        var backend = new OrderedEdits(source, null);
        step.PlanSettledField(backend, field => field.Tick);
        step.RegisterChange(new(0, SetWater: 1));
        step.RegisterChange(new(secondCell, AddHeat: 2));
        step.Tick(backend);
        Assert.Equal(ignored, step.LastIgnoredChangeCount);
        Assert.Equal(pending, step.PendingChangeCount);
        step.StageSettledField(backend, 1);
        Assert.Equal(2, backend.Captures);
        Assert.Equal(pending, step.PlanSettledField(backend, field => field.PendingChanges.Length));
    }

    [Theory]
    [InlineData("early")]
    [InlineData("absent")]
    [InlineData("twice")]
    [InlineData("token")]
    public void InvalidTransferBoundaryPublishesNeitherCommit(string fault)
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new OrderedEdits(source, fault);
        step.PlanSettledField(backend, field => field.Tick);
        step.RegisterChange(new(0, SetWater: 1));
        int commits = 0;
        Assert.Throws<FireSimStepInputException>(() => step.TryHandoffWithInput(backend, RemoveWetTree(),
            new(0, AddWater: 2), _ => commits++, () => commits++));
        Assert.Equal(0, commits);
        Assert.Throws<InvalidOperationException>(() => step.StageSettledField(backend, 1));
    }
}
