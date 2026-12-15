namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class ChangedFields(FireSimSnapshot state) : Backend(state), IFireSimFieldDeltaBackend
    {
        private readonly ushort[] _cells = state.Cells;
        private readonly uint[] _air = state.TransportFields;
        public bool ReportsTransport { get; set; } = true;
        public int Patches;
        public string? Fault;

        public CellDelta[] ReadDeltas(uint tick, FireSimFieldPatch patch)
        {
            Patches++;
            ushort fire = PackedCell.SetHeat(0, 6);
            patch.Apply(0, 0, fire | (5u << 16), 2, 21);
            patch.Apply(1, Fault == "air" ? 0u : 3u << 16, 1u << 16, 0, Fault == "slot" ? 8u : 0u);
            _cells[0] = fire;
            _air[0] = 5;
            _air[1] = 1;
            return [new(0, 0, fire, 2, 21)];
        }
    }

    private static FireSimSnapshot ActiveSource() =>
        FireSimSnapshotValidationTests.Valid() with { PendingChanges = [], TransportFields = [0, 3] };

    [Fact]
    public void OnePatchCarriesBothPlanesAndOnlyFireIsReturnedToListeners()
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ChangedFields(source);
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var cells, out var air));
        step.PlanSettledField(backend, s => s.Tick);
        var result = step.Tick(backend);
        Assert.Equal(0, Assert.Single(result.Deltas).CellIndex);
        Assert.Equal(2u, Assert.Single(step.StageSettledField(backend, 5)));
        Assert.Equal(1, backend.Captures);
        Assert.Equal(1, backend.Patches);
        Assert.Equal(0, cells[0]);
        Assert.Equal(3u, air[1]);
        Assert.True(step.TryObserveSettledField(backend, out var now, out var transport));
        Assert.Equal(source.Cells, now);
        Assert.Equal(source.TransportFields, transport);
        // Saves always sample the backend even after a successful patch.
        var saved = step.CaptureSnapshot(backend);
        Assert.Equal(2, backend.Captures);
        FireSimSnapshotInspection.RequireUnchanged(source with { Tick = source.Tick + 1 }, saved);
    }

    [Theory]
    [InlineData("slot")]
    [InlineData("air")]
    [InlineData("swap")]
    public void FailedPatchOrSwapNeverPublishesPartiallyUpdatedCells(string fault)
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ChangedFields(source) { Fault = fault, FailingStage = fault };
        step.StageSettledField(backend, 5);
        step.PlanSettledField(backend, s => s.Tick);
        Assert.Throws<FireSimStepInputException>(() => step.Tick(backend));
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
    }

    [Theory]
    [InlineData("external")]
    [InlineData("resource")]
    [InlineData("legacy")]
    [InlineData("save")]
    public void EditsAndIndependentReadsRequireFreshPlanes(string path)
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ChangedFields(source) { ReportsTransport = path != "legacy" };
        step.StageSettledField(backend, 5);
        step.PlanSettledField(backend, s => s.Tick);
        if (path == "external") step.RegisterChange(new(0, SetSmoke: 3));
        if (path == "save") step.CaptureSnapshot(backend);
        if (path == "resource") step.TryTickWithInput(backend, new(0, AddWater: 2), () => { });
        else step.Tick(backend);
        step.StageSettledField(backend, 5);
        Assert.Equal(0, backend.Patches);
        Assert.Equal(path == "save" ? 3 : 2, backend.Captures);
    }
}
