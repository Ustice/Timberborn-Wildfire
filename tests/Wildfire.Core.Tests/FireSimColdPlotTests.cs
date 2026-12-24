namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private static readonly FireSimMaterialDefinition Crop = new(WildfireMaterialClass.Crop, 3,
        WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 3, 1, 0);

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 7)]
    [InlineData(true, 0)]
    [InlineData(true, 7)]
    public void HarvestAndPlantingKeepSettledAshAndCommitTheExactMaterialReceipt(bool planting, byte taint)
    {
        var soil = FireSimBaselineDefinition.OpenSoil;
        var source = Quiet();
        int i = planting ? 1 : 0;
        source.Cells[i] = PackedCell.SetWater(planting ? (ushort)0 : (ushort)Crop.PackedMaterial, 2);
        source.CompanionFields[i] = planting ? soil.CompanionMaterial : Crop.CompanionMaterial;
        uint deposit = new WildfireTransportFieldState(0, 0, 0, 2, taint, false).Pack();
        source.TransportFields[i] = deposit;
        var request = planting ? FireSimMaterialHandoffRequest.Fresh(i, default, new(3, 22), Crop) :
            FireSimMaterialHandoffRequest.SetBaseline(i, new(2, 21), soil);
        var batch = new FireSimMaterialHandoffBatch(2, [request]);
        var after = PackedCell.SetWater((ushort)request.PackedMaterial, 2);
        var backend = new MaterialBackend(source)
        {
            FailingStage = "simulate",
            Receipts = [(uint)i, source.TargetIds[i], source.SlotIds[i], source.Cells[i], source.CompanionFields[i],
                request.Incoming.TargetId, request.Incoming.SlotId, after, request.CompanionMaterial, 1]
        };
        var step = new FireSimStepCoordinator(source, 2);
        step.StageSettledField(backend, 1);
        var prior = step.PlanSettledField(backend, _ => step.PlanningSequence!);
        Assert.NotNull(step.TryHandoffMaterial(backend, batch, receipt => Assert.True(receipt.Accepted)));
        Assert.Equal((5u, 0, 1), Assert.Single(backend.Edits));
        step.StageSettledField(backend, 1);
        var saved = step.PlanSettledField(backend, field =>
        {
            Assert.True(step.PlanningSequence!.SharesTransportWith(prior));
            return FireSimSnapshotValidation.ValidateAndClone(field);
        });
        Assert.Equal(1, backend.Captures);
        Assert.True(FireSimRest.IsStationary(saved));
        Assert.Equal(deposit, saved.TransportFields[i]);
        Assert.Equal(after, saved.Cells[i]);
        Assert.Equal(request.CompanionMaterial, saved.CompanionFields[i]);
        Assert.Equal(request.Incoming.TargetId, saved.TargetIds[i]);
        Assert.Equal(request.Incoming.SlotId, saved.SlotIds[i]);
    }

    [Fact]
    public void StackedPlotRequiresSupportAfterTheWholeTransfer()
    {
        var source = Quiet() with { Grid = new(1, 1, 2) };
        source.CompanionFields[1] = FireSimBaselineDefinition.OpenSoil.CompanionMaterial;
        source.TransportFields[1] = new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack();
        var upper = FireSimMaterialHandoffRequest.Fresh(1, default, new(3, 22), Crop);
        var lower = FireSimMaterialHandoffRequest.Fresh(0, new(2, 21), new(4, 23), Crop);
        Assert.True(FireSimRest.IsStationary(source));
        Assert.True(FireSimRest.PreservesAsh(source, new(2, [upper])));
        Assert.False(FireSimRest.PreservesAsh(source, new(2, [lower, upper])));
        source.CompanionFields[0] = Crop.CompanionMaterial;
        Assert.False(FireSimRest.PreservesAsh(source, new(2, [upper])));
    }
}
