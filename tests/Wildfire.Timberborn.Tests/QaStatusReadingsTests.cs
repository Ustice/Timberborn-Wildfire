namespace Wildfire.Core.Tests;

public sealed class QaStatusReadingsTests
{
    [Fact]
    public void AshReceiptsAndRangeSurveysKeepTheirOwnUnits()
    {
        var field = TimberbornAshFieldSummary.Empty with
        {
            ContaminatedBurnSourceCellCount = 2,
            ContaminatedAffectedCellCount = 7,
            GrowthFailedConsequenceCount = 1,
        };
        var ash = new AshSnapshot(field, 13, TimberbornTaintedAshSoilPoisoningSummary.Empty,
            new(9, 8, 1, 3, 2, 0), CollectedGoods: 3);

        var state = new TimberbornQaCommandState(true) { Ash = ash, Gatherers = new(5, 11, 4, 6) };

        Assert.Equal(13, state.AshFieldEntries);
        Assert.Equal(2, state.AshFieldContaminatedBurnSources);
        Assert.Equal(2, state.ContaminationFireContaminatedBurnSources);
        Assert.Equal(7, state.ContaminationFireContaminatedAffectedCells);
        Assert.Equal(1, state.AshFieldGrowthFailedApplications);
        Assert.Equal(3, state.AshWaterWashoutWaterTaintAttempts);
        Assert.Equal(2, state.AshWaterWashoutWaterTaintSuccesses);
        Assert.Equal(5, state.FertileAshGathererPosts);
        Assert.Equal(11, state.FertileAshCollectionCandidateCells);
        Assert.Equal(4, state.FertileAshCollectionReachableCells);
        Assert.Equal(3, state.FertileAshCollectedGoods);
        Assert.Null(state.FertileAshCollectionDepletedCells);
    }

    [Fact]
    public void ReadingGroupsLeaveNoAdditionalStateInThePublicReport()
    {
        var exposure = new TimberbornBeaverFieldExposureSnapshot(
            IsAvailable: true, SampledBeavers: 7, ExposedBeavers: 2,
            RespiratoryExposureCells: 8, BurnExposureCells: 0, ContaminatedSmokeCells: 5,
            ToxicExposureCells: 3, SteamCells: 0, TaintedAftermathCells: 0,
            SkippedNoPositionApi: 0, SkippedBoundedSampling: 0, UnavailableReason: "none", Classifications: []);
        var observed = new TimberbornQaCommandState(true) { Exposure = exposure };
        var expected = new TimberbornQaCommandState(true,
            ContaminationFireToxicSmokeCells: 3,
            BeaverFieldExposureAvailable: true,
            BeaverFieldExposureSampledBeavers: 7,
            BeaverFieldExposureExposedBeavers: 2,
            BeaverFieldExposureRespiratoryCells: 8,
            BeaverFieldExposureBurnCells: 0,
            BeaverFieldExposureContaminatedSmokeCells: 5,
            BeaverFieldExposureToxicCells: 3,
            BeaverFieldExposureSteamCells: 0,
            BeaverFieldExposureTaintedAftermathCells: 0,
            BeaverFieldExposureSkippedNoPositionApi: 0,
            BeaverFieldExposureSkippedBoundedSampling: 0,
            BeaverFieldExposureUnavailableReason: "none");

        Assert.Equal(expected, observed);
        var cleared = observed with { Exposure = TimberbornBeaverFieldExposureSnapshot.Unavailable("reloading") };
        Assert.Equal(0, cleared.ContaminationFireToxicSmokeCells);
        Assert.Equal(3, observed.ContaminationFireToxicSmokeCells);
    }

    [Fact]
    public void ANewDispatchDoesNotOverwriteTheLastPositiveReading()
    {
        var report = new TimberbornQaCommandState(true, LastPositiveWaterChangedTick: 40,
            LastPositiveWaterChangedCount: 7, LastDeltaConsumerDebugVisualCellCount: 12);
        var dispatch = TimberbornFireDeltaConsumerSummary.Empty with
        {
            WaterChangedCount = 0,
            DebugVisualUpdatedCellCount = 4,
            DebugVisualCellCount = 2,
            CropBurnFailedConsequenceCount = 5,
            TreeBurnFailedConsequenceCount = 3,
        };

        var current = report with { Dispatch = dispatch };

        Assert.Equal(0, current.LastDeltaConsumerWaterChangedCount);
        Assert.Equal(40u, current.LastPositiveWaterChangedTick);
        Assert.Equal(7, current.LastPositiveWaterChangedCount);
        Assert.Equal(4, current.LastDeltaConsumerDebugVisualUpdatedCellCount);
        Assert.Equal(12, current.LastDeltaConsumerDebugVisualCellCount);
        Assert.Equal(5, current.LastDeltaConsumerCropBurnFailedConsequenceCount);
        Assert.Equal(3, current.LastDeltaConsumerTreeBurnFailedConsequenceCount);
    }
}
