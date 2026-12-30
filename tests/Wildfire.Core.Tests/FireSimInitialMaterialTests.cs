namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class UploadBackend(FireSimSnapshot source) : Backend(source), IFireSimInitialMaterialWriter,
        IFireSimMaterialHandoffBackend
    {
        private readonly FireSimSnapshot _device = source;
        public int InitializationLimit { get; init; } = 2;
        public int Uploaded { get; private set; }
        public int Completed { get; private set; }
        public bool FailAfterFirstCell { get; init; }
        public bool TryReplacingReceipt { get; init; }

        public void UploadInitialMaterial(IReadOnlyList<FireSimMaterialCellReceipt> cells)
        {
            foreach (var cell in cells)
            {
                int index = cell.CellIndex;
                _device.Cells[index] = checked((ushort)cell.AppliedCell);
                _device.CompanionFields[index] = cell.AppliedCompanion;
                _device.TargetIds[index] = cell.Applied.TargetId;
                _device.SlotIds[index] = cell.Applied.SlotId;
                Uploaded++;
                if (FailAfterFirstCell) throw new InvalidOperationException("Interrupted upload");
            }
            if (TryReplacingReceipt && cells is System.Collections.ICollection { SyncRoot: FireSimMaterialCellReceipt[] rows })
                rows[0] = rows[0] with { AppliedCell = rows[0].AppliedCell ^ 1u };
        }

        public void CompleteColdEdit(uint tick, int count, int materials)
        {
            Assert.Equal(0, count);
            Completed += materials;
        }

        void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) =>
            throw new InvalidOperationException("Shader path");
    }

    private static FireSimMaterialHandoffRequest NewTree(int index, uint slot = 1) =>
        FireSimMaterialHandoffRequest.Fresh(index, default, new(7, slot),
            new(WildfireMaterialClass.Tree, 7, WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 6, 2, 1));

    [Fact]
    public void TheUploadViewCannotChangeTheFuelAcknowledgedByTheCoordinator()
    {
        var source = LargeQuietField();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new UploadBackend(source) { TryReplacingReceipt = true };
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        step.TryHandoffMaterial(backend, new(1, [NewTree(0)]), _ => { });
        Assert.Equal(1, backend.Uploaded);
        step.StageSettledField(backend, 1);
        var committed = step.PlanSettledField(backend, FireSimSnapshotValidation.ValidateAndClone);
        FireSimSnapshotInspection.RequireUnchanged(committed, step.CaptureSnapshot(backend));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    public void NewSlotsOnBareSoilAndAirMatchThePublishedFieldAndIndependentSave(int soilWater, int airWater)
    {
        var source = LargeQuietField();
        source.CompanionFields[0] = FireSimBaselineDefinition.OpenSoil.CompanionMaterial;
        int last = source.Grid.CellCount - 1;
        source.Cells[0] = PackedCell.SetWater(0, soilWater);
        source.Cells[last] = PackedCell.SetWater(0, airWater);
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new UploadBackend(source) { FailingStage = "read" };
        var batch = new FireSimMaterialHandoffBatch(1, [NewTree(last, 2), NewTree(0)]);
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var prior, out _));
        step.PlanSettledField(backend, s => s.Tick);
        FireSimMaterialHandoffReceipt? receipt = null;
        var result = step.TryHandoffMaterial(backend, batch, value => receipt = value);
        Assert.Empty(result!.Value.Deltas);
        Assert.Equal(2, backend.Uploaded);
        Assert.Equal(2, backend.Completed);
        Assert.Empty(backend.Applied);
        Assert.True(receipt!.Accepted);
        Assert.Equal(FireSimBaselineDefinition.OpenSoil.CompanionMaterial, receipt.Cells[0].PriorCompanion);
        Assert.Equal(0u, receipt.Cells[1].PriorCompanion);
        Assert.Equal(PackedCell.SetWater(0, soilWater), prior[0]);
        Assert.Equal(PackedCell.SetWater(0, airWater), prior[last]);
        Assert.Equal((uint)prior[0], receipt.Cells[0].PriorCell);
        Assert.Equal((uint)prior[last], receipt.Cells[1].PriorCell);
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var after, out _));
        Assert.Equal(soilWater, PackedCell.Water(after[0]));
        Assert.Equal(airWater, PackedCell.Water(after[last]));
        Assert.Equal(6, PackedCell.Fuel(after[0]));
        Assert.Equal(6, PackedCell.Fuel(after[last]));
        Assert.Equal(0, after[1]);
        var carried = step.PlanSettledField(backend, FireSimSnapshotValidation.ValidateAndClone);
        Assert.Equal(1, backend.Captures);
        Assert.Equal(1u, carried.MaterialAuthority.LastAttemptToken);
        Assert.Equal(2, carried.MaterialAuthority.KnownSlots.Length);
        Assert.Empty(carried.MaterialAuthority.Archives);
        FireSimSnapshotInspection.RequireUnchanged(carried, step.CaptureSnapshot(backend));
    }

    [Fact]
    public void IncompleteInitializationCannotPublishOrReplayTheFirstCell()
    {
        var source = LargeQuietField();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new UploadBackend(source) { FailAfterFirstCell = true };
        var batch = new FireSimMaterialHandoffBatch(1, [NewTree(1), NewTree(2, 2)]);
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        var failure = Assert.Throws<FireSimStepInputException>(() =>
            step.TryHandoffMaterial(backend, batch, _ => Assert.Fail()));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.Equal(1, backend.Uploaded);
        Assert.Equal(0, backend.Completed);
        Assert.Throws<InvalidOperationException>(() => step.TryHandoffMaterial(backend, batch, _ => Assert.Fail()));
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
    }

    [Theory]
    [InlineData("fuel")]
    [InlineData("solid")]
    [InlineData("contamination")]
    [InlineData("river")]
    [InlineData("ash")]
    [InlineData("heat")]
    [InlineData("queued")]
    [InlineData("paid")]
    [InlineData("capacity")]
    [InlineData("mixed")]
    [InlineData("no plan")]
    public void OneIneligibleCellOrInputKeepsTheWholeTransactionOnTheShader(string reason)
    {
        var source = LargeQuietField();
        if (reason == "fuel") source.Cells[1] = PackedCell.SetFuel(0, 1);
        if (reason == "solid") source.Cells[1] = (ushort)FireSimBaselineDefinition.SolidTerrain.PackedMaterial;
        if (reason == "contamination") source.CompanionFields[1] =
            (WildfireMaterialFieldState.Empty with { SoilContamination = 1 }).Pack();
        if (reason == "ash")
        {
            source.CompanionFields[1] = FireSimBaselineDefinition.OpenSoil.CompanionMaterial;
            source.TransportFields[1] = new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack();
        }
        if (reason == "river") source.CompanionFields[1] = FireSimBaselineDefinition.Badwater.CompanionMaterial;
        if (reason == "heat") source.Cells[1] = PackedCell.SetHeat(0, 1);
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new UploadBackend(source) { InitializationLimit = reason == "capacity" ? 1 : 2 };
        var other = reason == "mixed" ? FireSimMaterialHandoffRequest.SetBaseline(1, default,
            FireSimBaselineDefinition.Water) : NewTree(1, 2);
        var batch = new FireSimMaterialHandoffBatch(1, [NewTree(0), other]);
        if (reason == "queued") step.RegisterChange(new(2, SetWater: 1));
        if (reason != "no plan")
        {
            step.StageSettledField(backend, 1);
            step.PlanSettledField(backend, s => s.Tick);
        }
        var failure = Assert.Throws<FireSimStepInputException>(() =>
        {
            if (reason == "paid")
                step.TryHandoffWithInput(backend, batch, new(2, SetWater: 3), _ => Assert.Fail(), () => Assert.Fail());
            else step.TryHandoffMaterial(backend, batch, _ => Assert.Fail());
        });
        Assert.Equal("Shader path", failure.InnerException!.Message);
        Assert.Equal(0, backend.Uploaded);
        Assert.Equal(0, backend.Completed);
    }
}
