namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class MaterialBackend(FireSimSnapshot source) : Backend(source),
        IFireSimColdEditBackend, IFireSimMaterialHandoffBackend
    {
        public List<(uint Tick, int Water, int Materials)> Edits { get; } = [];
        public uint[] Receipts = [];
        public void CompleteColdEdit(uint tick, int count, int materials) => Edits.Add((tick, count, materials));
        void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int count) { }
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => [2, 1, 1, uint.MaxValue];
        uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count) => Receipts;
    }

    private static FireSimMaterialHandoffBatch RemoveWetTree() => new(2,
        [FireSimMaterialHandoffRequest.SetBaseline(0, new(2, 21), FireSimBaselineDefinition.Water)]);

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
            Deltas = [new(0, source.Cells[0], soaked, 2, 21)],
            Receipts = [0, 2, 21, soaked, 0, 0, 0, exposed, water.CompanionMaterial, 1]
        };
        step.StageSettledField(backend, 1);
        step.PlanSettledField(backend, s => s.Tick);
        step.RegisterChange(new(0, SetWater: 3));
        int commits = 0;
        var result = step.TryHandoffMaterial(backend, RemoveWetTree(), receipt =>
        {
            Assert.True(receipt.Accepted);
            commits++;
        });
        Assert.Equal(1, commits);
        Assert.Equal(backend.Deltas[0], Assert.Single(result!.Value.Deltas));
        Assert.Equal((5u, 1, 1), Assert.Single(backend.Edits));
        Assert.Empty(step.StageSettledField(backend, 1));
        step.PlanSettledField(backend, state =>
        {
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
    public void MaterialUnderLandedAshAlwaysWakesTransport(int ashIndex)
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
