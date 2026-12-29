namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class MaterialBackend(FireSimSnapshot source) : Backend(source),
        IFireSimWetnessWriter, IFireSimMaterialHandoffBackend
    {
        public List<(uint Tick, int Water, int Materials)> Edits { get; } = [];
        public uint[] Receipts = [];
        public int WetnessUploadLimit { get; init; }
        public void UploadWetness(ReadOnlySpan<CellDelta> edits) => Assert.Fail("Cannot split a transfer.");
        public void CompleteColdEdit(uint tick, int count, int materials) => Edits.Add((tick, count, materials));
        void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) { }
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => [2, 1, 1, uint.MaxValue];
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count) => Receipts;
    }

    private static FireSimMaterialHandoffBatch RemoveWetTree() => new(2,
        [FireSimMaterialHandoffRequest.SetBaseline(0, new(2, 21), FireSimBaselineDefinition.Water)]);

    [Fact]
    public void RemovingOneTreeUpdatesAPreviouslyPublishedLargeFieldWithoutAWetnessCommand()
    {
        var tree = Quiet();
        var source = LargeQuietField() with { MaterialAuthority = tree.MaterialAuthority };
        tree.Cells.CopyTo(source.Cells, 0);
        tree.TargetIds.CopyTo(source.TargetIds, 0);
        tree.SlotIds.CopyTo(source.SlotIds, 0);
        var water = FireSimBaselineDefinition.Water;
        var backend = new MaterialBackend(source)
        {
            FailingStage = "simulate",
            Receipts = [0, 2, 21, tree.Cells[0], 0, 0, 0, water.PackedMaterial, water.CompanionMaterial, 1]
        };
        var step = new FireSimStepCoordinator(source, 2);
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var before, out var air));
        var prior = step.PeekSettledMaterial(backend, out _, out _, out _);
        step.PlanSettledField(backend, s => s.Tick);
        step.TryHandoffMaterial(backend, RemoveWetTree(), receipt => Assert.True(receipt.Accepted));
        Assert.Equal((5u, 0, 1), Assert.Single(backend.Edits));
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var after, out var sameAir));
        var changed = step.PeekSettledMaterial(backend, out _, out _, out _);
        Assert.NotNull(prior);
        Assert.False(changed!.SharesBaselineWith(prior));
        Assert.Same(air, sameAir);
        Assert.Equal(tree.Cells[0], before[0]);
        Assert.Equal((ushort)water.PackedMaterial, after[0]);
    }

    [Fact]
    public void FloodBeforeTreeRemovalArchivesWetFuelAndCarriesNewAuthorityIntoNextPlan()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var water = FireSimBaselineDefinition.Water;
        ushort soaked = PackedCell.SetWater(source.Cells[0], 3);
        ushort exposed = PackedCell.SetWater((ushort)water.PackedMaterial, 3);
        var backend = new MaterialBackend(source)
        {
            FailingStage = "simulate",
            WetnessUploadLimit = 2,
            Deltas = [new(0, source.Cells[0], soaked, 2, 21)],
            Receipts = [0, 2, 21, soaked, 0, 0, 0, exposed, water.CompanionMaterial, 1]
        };
        step.StageSettledField(backend, 1);
        Assert.True(step.TryObserveSettledField(backend, out var before, out _));
        var original = step.PlanSettledField(backend, _ => step.PlanningSequence);
        step.RegisterChange(new(0, SetWater: 3));
        int commits = 0;
        var batch = RemoveWetTree();
        var result = step.TryHandoffMaterial(backend, batch, receipt =>
        {
            Assert.True(receipt.Accepted);
            commits++;
        });
        Assert.Equal(1, commits);
        Assert.Equal(backend.Deltas[0], Assert.Single(result!.Value.Deltas));
        Assert.Equal((5u, 1, 1), Assert.Single(backend.Edits));
        Assert.Empty(step.StageSettledField(backend, 1));
        Assert.True(step.TryObserveSettledField(backend, out var after, out _));
        Assert.Equal(source.Cells[0], before[0]);
        Assert.Equal(exposed, after[0]);
        var settled = step.PeekSettledMaterial(backend, out _, out _, out _, out _);
        Assert.True(settled!.AppliedWhileCold(original!, batch));
        Assert.False(settled.AppliedWhileCold(original!, RemoveWetTree()));
        step.PlanSettledField(backend, state =>
        {
            Assert.NotNull(step.PlanningSequence);
            Assert.NotSame(original, step.PlanningSequence);
            Assert.True(step.PlanningSequence.SharesTransportWith(original));
            Assert.Equal(5u, state.Tick);
            Assert.Equal(2u, state.MaterialAuthority.LastAttemptToken);
            Assert.Equal(soaked, state.MaterialAuthority.Archives.Single(a => a.Identity.TargetId == 2).PackedCell);
            Assert.Equal(exposed, state.Cells[0]);
            Assert.Equal(water.CompanionMaterial, state.CompanionFields[0]);
            Assert.Equal(0u, state.TargetIds[0]);
            Assert.Equal(0u, state.SlotIds[0]);
            FireSimSnapshotValidation.ValidateAndClone(state);
            return 0;
        });
        Assert.Equal(1, backend.Captures);
    }

    [Fact]
    public void AnAcceptedBatchSurvivesUninterruptedRestButNotAnotherColdEdit()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var water = FireSimBaselineDefinition.Water;
        var backend = new MaterialBackend(source)
        {
            FailingStage = "simulate",
            Receipts = [0, 2, 21, source.Cells[0], 0, 0, 0, water.PackedMaterial, water.CompanionMaterial, 1]
        };
        var batch = RemoveWetTree();
        step.StageSettledField(backend, 1);
        var before = step.PlanSettledField(backend, _ => step.PlanningSequence!);
        step.TryHandoffMaterial(backend, batch, receipt => Assert.True(receipt.Accepted));
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, state => state.Tick);
        step.Tick(backend);
        step.StageSettledField(backend, 1);
        var rested = step.PeekSettledMaterial(backend, out _, out _, out _, out _);
        Assert.True(rested!.AppliedWhileCold(before, batch));

        ushort cell = step.PlanSettledField(backend, state => state.Cells[0]);
        step.RegisterChange(new(0, SetWater: 3));
        backend.Deltas = [new(0, cell, PackedCell.SetWater(cell, 3), 0, 0)];
        step.Tick(backend);
        step.StageSettledField(backend, 1);
        var changed = step.PeekSettledMaterial(backend, out _, out _, out _, out _);
        Assert.False(changed!.AppliedWhileCold(before, batch));
        Assert.Equal(1, backend.Captures);
    }

    [Fact]
    public void AResourcePairedWithAMaterialChangeStillRequiresOrdinarySimulationAndPayment()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var water = FireSimBaselineDefinition.Water;
        var backend = new MaterialBackend(source)
        {
            Receipts = [0, 2, 21, source.Cells[0], 0, 0, 0, water.PackedMaterial, water.CompanionMaterial, 1]
        };
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        var commits = new List<string>();
        Assert.NotNull(step.TryHandoffWithInput(backend, RemoveWetTree(), new(1, SetWater: 3),
            _ => commits.Add("material"), () => commits.Add("water")));
        Assert.Equal(["material", "water"], commits);
        Assert.Empty(backend.Edits);
        Assert.Equal(2, backend.Applied.Length);
        Assert.NotNull(backend.Applied[0].MaterialHandoff);
        Assert.Equal((byte)3, backend.Applied[1].SetWater);
    }

    [Fact]
    public void OrderFromMaterialCallbackInvalidatesTheCarriedField()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var water = FireSimBaselineDefinition.Badwater;
        var batch = new FireSimMaterialHandoffBatch(2, [FireSimMaterialHandoffRequest.SetBaseline(1, default, water)]);
        var backend = new MaterialBackend(source)
        {
            Receipts = [1, 0, 0, source.Cells[1], 0, 0, 0, source.Cells[1] | water.PackedMaterial, water.CompanionMaterial, 1]
        };
        step.StageSettledField(backend, 1);
        var planned = step.PlanSettledField(backend, _ => step.PlanningSequence!);
        step.TryHandoffMaterial(backend, batch, _ => step.RegisterChange(new(0, Ignite: true)));
        Assert.Equal((5u, 0, 1), Assert.Single(backend.Edits));
        step.StageSettledField(backend, 1);
        Assert.Equal(2, backend.Captures);
        var replacement = step.PeekSettledMaterial(backend, out _, out _, out _, out _);
        Assert.False(replacement?.AppliedWhileCold(planned, batch) == true);
        Assert.True(Assert.Single(step.PlanSettledField(backend, s => s.PendingChanges)).Ignite);
    }

    [Fact]
    public void AProtocolValidReceiptWithTheWrongPriorCellCannotBePublished()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var water = FireSimBaselineDefinition.Water;
        var backend = new MaterialBackend(source)
        {
            Receipts = [0, 2, 21, 0, 0, 0, 0, water.PackedMaterial, water.CompanionMaterial, 1]
        };
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        int commits = 0;
        var failure = Assert.Throws<FireSimStepInputException>(() =>
            step.TryHandoffMaterial(backend, RemoveWetTree(), _ => commits++));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.Contains("settled field", failure.InnerException!.Message);
        Assert.Equal(0, commits);
        Assert.Empty(backend.Edits);
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void FloodingTheDepositOrChangingTheCellBelowItWakesTransport(int ashIndex)
    {
        var source = Quiet() with { Grid = new(1, 1, 2) };
        source.CompanionFields[1] = (uint)WildfireMaterialClass.Tree;
        source.TransportFields[ashIndex] = new WildfireTransportFieldState(0, 0, 0, 3, 7, false).Pack();
        Assert.True(FireSimRest.IsStationary(source));
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new MaterialBackend(source) { FailingStage = "simulate" };
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        var failure = Assert.Throws<FireSimStepInputException>(() =>
            step.TryHandoffMaterial(backend, RemoveWetTree(), _ => Assert.Fail()));
        Assert.Equal("simulate", failure.InnerException!.Message);
        Assert.Empty(backend.Edits);
    }
}
