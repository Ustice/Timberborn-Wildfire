namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    [Fact]
    public void EqualFuelUseProducesTheSameExhaustAcrossWorkIntervals()
    {
        float work = 0;
        for (int i = 0; i < 16; i++) work = Exhaust.Accumulate(work, 1f / 16, 5);
        Assert.Equal(Exhaust.Accumulate(0, 2, 10), work, 5);
        Assert.Equal(6.4f, work, 5);
    }

    [Fact]
    public void ExhaustOnlyRaisesHeatAndCleanSmokeInFreeAir()
    {
        var step = new FireSimStepCoordinator(12, 10);
        var backend = new RecordingBackend();
        step.OfferExhaust(0, 0, default);
        step.OfferExhaust(0, 0, default);
        step.OfferExhaust(1, PackedCell.SetHeat(0, 9), default);
        step.OfferExhaust(2, 0, Gas(2, 5, 0).Air);
        step.OfferExhaust(3, 0, Gas(3, 2, 1).Air);
        step.OfferExhaust(4, PackedCell.SetWater(0, 1), default);
        step.OfferExhaust(5, PackedCell.SetFuel(0, 1), default);
        step.OfferExhaust(6, PackedCell.SetTerrain(0, 1), default);
        step.OfferExhaust(7, PackedCell.SetBurningLevel(0, 1), default);
        step.Tick(backend);
        Assert.Equal([new(0, SetHeat: 4, SetSmoke: 4), new(1, SetSmoke: 4), new(2, SetHeat: 4)], backend.AppliedChanges);
        Assert.False(step.HasExhaust);
    }

    [Fact]
    public void DraftAndPlayerEditsKeepTheirClaimsAgainstExhaust()
    {
        var step = new FireSimStepCoordinator(12, 5);
        var backend = new RecordingBackend();
        step.OfferExhaust(2, 0, default);
        step.OfferExhaust(3, 0, default);
        step.OfferFan(default, 1000, [Gas(1, 2), Gas(2)], _ => { });
        var flood = new FireSimChange(3, SetWater: 2);
        step.RegisterChange(flood);
        step.Tick(backend);
        Assert.Equal([Puff(1, 0), Puff(2, 2), flood], backend.AppliedChanges);
    }
}

public sealed partial class FireSimSnapshotCoordinatorTests
{
    [Fact]
    public void ExhaustWakesAQuietFieldEvenAlongsideAnUnrelatedWetnessEdit()
    {
        var source = QuietField(new(2, 1, 1));
        var backend = new MaterialBackend(source);
        var step = new FireSimStepCoordinator(source, 2);
        step.StageSettledField(backend, 1);
        var flood = new FireSimChange(1, SetWater: 1);
        step.RegisterChange(flood);
        step.OfferExhaust(0, 0, default);
        step.Tick(backend);
        Assert.Empty(backend.Rested);
        Assert.Empty(backend.Edits);
        Assert.Equal([new(0, SetHeat: 4, SetSmoke: 4), flood], backend.Applied);
    }
}
