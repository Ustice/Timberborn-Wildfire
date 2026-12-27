namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class ChangedFields(FireSimSnapshot state) : Backend(state), IFireSimFieldDeltaBackend, IFireSimSoilWriter
    {
        private readonly uint[] _companion = state.CompanionFields;
        public void UploadSoil(uint[] companions, int start, int count) =>
            Array.Copy(companions, start, _companion, start, count);
        private readonly ushort[] _cells = state.Cells;
        private readonly uint[] _air = state.TransportFields;
        public bool ReportsTransport { get; set; } = true;
        public int Patches;
        public string? Fault;

        public bool ReportsInputs => false;
        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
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

    private sealed class ActiveTransfer(FireSimSnapshot state) : Backend(state),
        IFireSimFieldDeltaBackend, IFireSimMaterialHandoffBackend
    {
        private readonly ushort _prior = state.Cells[0];
        private readonly uint _incoming = FireSimBaselineDefinition.Water.PackedMaterial;
        public bool ReportsTransport => true;
        public bool StaleOwner;
        public bool TransferOnly;
        public int Receipts;
        void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) { }
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => [2, 1, 1, uint.MaxValue];
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count)
        {
            Receipts++;
            return [0, 2, 21, _prior, 0, 0, 0, _incoming, FireSimBaselineDefinition.Water.CompanionMaterial, 1];
        }

        public bool ReportsInputs => false;
        public CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch)
        {
            Assert.Equal(1, Receipts);
            if (TransferOnly) return [];
            patch.Apply(0, _incoming, _incoming | (2u << 16), StaleOwner ? 2u : 0u, StaleOwner ? 21u : 0u);
            return [];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransferChecksAirAgainstIncomingSlotAndCommitsOnlyOnce(bool stale)
    {
        var source = Quiet() with { TransportFields = [0, 3] };
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ActiveTransfer(source) { StaleOwner = stale };
        // Fresh planning after a save also supplies a complete baseline.
        step.PlanSettledField(backend, s => s.Tick);
        int commits = 0;
        void Transfer() => step.TryHandoffMaterial(backend, RemoveWetTree(), _ => commits++);
        if (stale)
        {
            Assert.Throws<FireSimStepInputException>(Transfer);
            Assert.Equal(0, commits);
            Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
            return;
        }
        Transfer();
        Assert.Equal(1, commits);
        Assert.Equal(1, backend.Receipts);
        Assert.Empty(step.StageSettledField(backend, 1));
        Assert.Equal(1, backend.Captures);
        step.PlanSettledField(backend, result =>
        {
            Assert.Equal(0u, result.TargetIds[0]);
            Assert.Equal(0u, result.SlotIds[0]);
            Assert.Equal(2u, result.TransportFields[0]);
            Assert.Equal(2u, result.MaterialAuthority.LastAttemptToken);
            Assert.Contains(result.MaterialAuthority.Archives, a => a.Identity == new FireSimMaterialIdentity(2, 21));
            return FireSimSnapshotValidation.ValidateAndClone(result).Tick;
        });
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
