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

        public void UploadInitialMaterial(FireSimMaterialHandoffBatch batch)
        {
            foreach (var request in batch.Requests)
            {
                int index = request.CellIndex;
                _device.Cells[index] = checked((ushort)request.PackedMaterial);
                _device.CompanionFields[index] = request.CompanionMaterial;
                _device.TargetIds[index] = request.Incoming.TargetId;
                _device.SlotIds[index] = request.Incoming.SlotId;
                Uploaded++;
                if (FailAfterFirstCell) throw new InvalidOperationException("Interrupted upload");
            }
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
    public void NewSlotsOnBareSoilAndAirMatchThePublishedFieldAndIndependentSave()
    {
        var source = LargeQuietField();
        source.CompanionFields[0] = FireSimBaselineDefinition.OpenSoil.CompanionMaterial;
        int last = source.Grid.CellCount - 1;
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
        Assert.Equal(0, prior[last]);
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var after, out _));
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
    [InlineData("wet")]
    [InlineData("river")]
    [InlineData("heat")]
    [InlineData("queued")]
    [InlineData("paid")]
    [InlineData("capacity")]
    [InlineData("mixed")]
    [InlineData("no plan")]
    public void OneIneligibleCellOrInputKeepsTheWholeTransactionOnTheShader(string reason)
    {
        var source = LargeQuietField();
        if (reason == "wet") source.Cells[1] = PackedCell.SetWater(0, 1);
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
