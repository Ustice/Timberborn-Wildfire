using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// Translate the live runtime into the stable command protocol only on demand.
// In particular, an unloaded world must not retain the last world's readings.
internal sealed class TimberbornQaRuntimeDiagnostics :
    ITimberbornQaCommandStateProvider, ITimberbornQaSimulatorPreflight, ITimberbornQaAshCellProbe
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornSelectedCropTargetProvider _crops;

    internal TimberbornQaRuntimeDiagnostics(TimberbornFireRuntime runtime, TimberbornSelectedCropTargetProvider crops)
    {
        _runtime = runtime;
        _crops = crops;
    }

    public bool PrepareSimulatorChange()
    {
        if (!_runtime.IsWildfireEnabled()) return false;
        _runtime.SynchronizeCurrentTick();
        return true;
    }

    public TimberbornQaCommandState GetState()
    {
        var overview = Describe(_runtime.DescribeWorld());
        return _runtime.ReadySystem is { } fire ? ReadLiveState(overview, fire) : overview;
    }

    private static TimberbornQaCommandState Describe(RuntimeOverview status)
    {
        var currentPreset = status.Preset;
        var releaseSnapshot = status.Settings;
        return new TimberbornQaCommandState(
            IsSimulatorIntegrated: false,
            IsGameContextRuntimeLoaded: status.Loaded,
            WildfireEnabled: releaseSnapshot.IsWildfireEnabled,
            VisualIntensityPercent: releaseSnapshot.VisualIntensityPercent,
            VisualDebugVisibility: releaseSnapshot.VisualDebugVisibility.ToString().ToLowerInvariant(),
            VisualDebugOverlayEnabled: releaseSnapshot.IsVisualDebugOverlayEnabled,
            CompatibilityProbeStatus: status.Compatibility.StatusToken,
            CompatibilityProbeDegraded: status.Compatibility.IsDegraded,
            CompatibilityProbeRequiredPassed: status.Compatibility.PassedRequiredProbeCount,
            CompatibilityProbeRequiredTotal: status.Compatibility.RequiredProbeCount,
            CompatibilityProbeOptionalPassed: status.Compatibility.PassedOptionalProbeCount,
            CompatibilityProbeOptionalTotal: status.Compatibility.OptionalProbeCount,
            CompatibilityProbeDegradedFeatures: status.Compatibility.DegradedFeatureToken,
            FireSimPresetName: currentPreset.Name,
            FireSimPresetIgnitionPoint: currentPreset.Parameters.IgnitionPoint,
            FireSimPresetWaterIgnitionPenalty: currentPreset.Parameters.FireWaterIgnitionPenalty,
            FireSimPresetFuelHeatWeight: currentPreset.Parameters.FireFuelHeatWeight,
            FireSimPresetFuelBurnDownNumerator: currentPreset.Parameters.FireFuelBurnDownPressureNumerator,
            FireSimPresetFuelBurnDownDenominator: currentPreset.Parameters.FireFuelBurnDownPressureDenominator,
            SustainedIgnitionDispatchTicks: currentPreset.SustainedIgnitionDispatchTicks,
            WorldImportTotalSources: status.Import?.TotalSources,
            WorldImportTerrainSources: status.Import?.Count(WildfireMaterialClass.Terrain),
            WorldImportVegetationSources: status.Import?.Count(WildfireMaterialClass.Vegetation),
            WorldImportTreeSources: status.Import?.Count(WildfireMaterialClass.Tree),
            WorldImportCropSources: status.Import?.Count(WildfireMaterialClass.Crop),
            WorldImportBuildingSources: status.Import?.Count(WildfireMaterialClass.Building),
            WorldImportStorageSources: status.Import?.Count(WildfireMaterialClass.Storage),
            WorldImportInfrastructureSources: status.Import?.Count(WildfireMaterialClass.Infrastructure),
            WorldImportWaterSources: status.Import?.Count(WildfireMaterialClass.Water),
            WorldImportBadwaterSources: status.Import?.Count(WildfireMaterialClass.Badwater),
            WorldImportResolvedEmptyCells: status.Import?.ResolvedCount(WildfireMaterialClass.Empty),
            WorldImportResolvedTerrainCells: status.Import?.ResolvedCount(WildfireMaterialClass.Terrain),
            WorldImportResolvedVegetationCells: status.Import?.ResolvedCount(WildfireMaterialClass.Vegetation),
            WorldImportResolvedTreeCells: status.Import?.ResolvedCount(WildfireMaterialClass.Tree),
            WorldImportResolvedCropCells: status.Import?.ResolvedCount(WildfireMaterialClass.Crop),
            WorldImportResolvedBuildingCells: status.Import?.ResolvedCount(WildfireMaterialClass.Building),
            WorldImportResolvedStorageCells: status.Import?.ResolvedCount(WildfireMaterialClass.Storage),
            WorldImportResolvedInfrastructureCells: status.Import?.ResolvedCount(WildfireMaterialClass.Infrastructure),
            WorldImportResolvedWaterCells: status.Import?.ResolvedCount(WildfireMaterialClass.Water),
            WorldImportResolvedBadwaterCells: status.Import?.ResolvedCount(WildfireMaterialClass.Badwater),
            PersistentRestoreNoLiveFuelCellsCleared: 0);
    }

    private TimberbornQaCommandState ReadLiveState(TimberbornQaCommandState overview, TimberbornFireSystem fireSystem)
    {
        TimberbornFireDeltaConsumerSummary deltaConsumerSummary = fireSystem.LastDeltaConsumerSummary;
        TimberbornContaminationFireConsequenceSummary contaminationFireSummary =
            fireSystem.ContaminationFireSummary;
        TimberbornGpuVisualFieldSurfaceState visualFieldSurfaceState = fireSystem.VisualFieldSurfaceState;
        var presentation = _runtime.ReadPresentation();
        var burnDurationProof = fireSystem.ActiveQa?.BurnDurationProofState ?? TimberbornQaBurnDurationProofState.Placeholder;
        var beaverExposure = _runtime.LastExposure;
        var beaverFieldBehaviorCounters = _runtime.BeaverBehavior;
        var damage = _runtime.CurrentDamage;
        var burnDamageRegistrationSummary = damage?.LastRegistrationSummary ?? TimberbornBurnDamageRegistrationSummary.Empty;
        var targets = damage?.States.Values ?? Array.Empty<TimberbornBurnDamageTargetState>();
        var cropBurnSummary = TimberbornCropBurnTargetClassifier.SummarizeRegisteredTargets(targets);
        var treeBurnSummary = TimberbornTreeBurnTargetClassifier.SummarizeRegisteredTargets(targets);
        var sustainedHeatState = fireSystem.ActiveQa?.QaDeltaStimulusSustainedHeatState;
        var selectedCropDiagnostics = _crops.LastDiagnostics;
        var ash = _runtime.ReadAsh(fireSystem.LastTick ?? 0);

        return overview with
        {
            IsSimulatorIntegrated = true,
            Width = fireSystem.Width,
            Height = fireSystem.Height,
            Depth = fireSystem.Depth,
            TickCount = fireSystem.LastTick,
            QueuedChangeCount = fireSystem.RegisteredChangeCountSinceLastDispatch,
            LastDeltaCount = fireSystem.LastDeltaCount,
            LastDeltaConsumerChangedCellCount = deltaConsumerSummary.ChangedCellCount,
            LastDeltaConsumerDebugVisualUpdatedCellCount = deltaConsumerSummary.DebugVisualUpdatedCellCount,
            LastDeltaConsumerDebugVisualCellCount = fireSystem.DebugVisualCellCount,
            LastDeltaConsumerStartedBurningCount = deltaConsumerSummary.StartedBurningCount,
            LastDeltaConsumerFuelDepletedCount = deltaConsumerSummary.FuelDepletedCount,
            LastDeltaConsumerWaterChangedCount = deltaConsumerSummary.WaterChangedCount,
            LastPositiveWaterChangedTick = fireSystem.LastPositiveWaterChangedTick,
            LastPositiveWaterChangedCount = fireSystem.LastPositiveWaterChangedCount,
            LastDeltaConsumerVisualEffectEventCount = deltaConsumerSummary.VisualEffectEventCount,
            LastDeltaConsumerVisualEffectFailureCount = deltaConsumerSummary.VisualEffectFailureCount,
            LastDeltaConsumerGameplayConsequenceCount = deltaConsumerSummary.GameplayConsequenceCount,
            LastDeltaConsumerBuildingBurnoutConsideredDeltaCount = deltaConsumerSummary.BuildingBurnoutConsideredDeltaCount,
            LastDeltaConsumerBuildingBurnoutMatchedCellCount = deltaConsumerSummary.BuildingBurnoutMatchedCellCount,
            LastDeltaConsumerBuildingBurnoutAppliedConsequenceCount = deltaConsumerSummary.BuildingBurnoutAppliedConsequenceCount,
            BurnDamageRegisteredTargetCount = burnDamageRegistrationSummary.TargetCount,
            BurnDamageRegisteredOwnedCellCount = burnDamageRegistrationSummary.OwnedCellCount,
            BurnDamageRegisteredUnknownSpecCount = burnDamageRegistrationSummary.UnknownSpecCount,
            BurnDamageRegisteredMissingResourceCount = burnDamageRegistrationSummary.MissingResourceCount,
            BurnDamageRegisteredTotalCapacity = burnDamageRegistrationSummary.TotalDamageCapacity,
            BurnDamageRegisteredZeroCapacityTargetCount = burnDamageRegistrationSummary.ZeroCapacityTargetCount,
            BurnDamageRegisteredCropBurnTargetCount = cropBurnSummary.TargetCount,
            BurnDamageRegisteredCropBurnOwnedCellCount = cropBurnSummary.OwnedCellCount,
            BurnDamageRegisteredTreeBurnTargetCount = treeBurnSummary.TargetCount,
            BurnDamageRegisteredTreeBurnOwnedCellCount = treeBurnSummary.OwnedCellCount,
            QaDeltaStimulusTargetCellIndex = sustainedHeatState?.CellIndex,
            QaDeltaStimulusTargetX = sustainedHeatState?.X,
            QaDeltaStimulusTargetY = sustainedHeatState?.Y,
            QaDeltaStimulusTargetZ = sustainedHeatState?.Z,
            QaDeltaStimulusTargetSource = sustainedHeatState?.TargetSource,
            QaDeltaStimulusSustainedHeatSetCell = sustainedHeatState?.SetCell,
            QaDeltaStimulusSustainedHeatRequestedCycleCount = sustainedHeatState?.RequestedCycleCount,
            QaDeltaStimulusSustainedHeatCompletedCycleCount = sustainedHeatState?.CompletedCycleCount,
            QaDeltaStimulusSustainedHeatRemainingCycleCount = sustainedHeatState?.RemainingCycleCount,
            QaDeltaStimulusSustainedHeatQueuedCycleNumber = sustainedHeatState?.QueuedCycleNumber,
            QaDeltaStimulusSustainedHeatLastCompletedTick = sustainedHeatState?.LastCompletedTick,
            QaDeltaStimulusSustainedHeatActive = sustainedHeatState?.IsActive ?? false,
            SelectedCropTargetSelectionState = selectedCropDiagnostics.SelectionState,
            SelectedCropTargetObjectType = selectedCropDiagnostics.SelectedObjectType,
            SelectedCropTargetObjectName = selectedCropDiagnostics.SelectedObjectName,
            SelectedCropTargetBlockObjectName = selectedCropDiagnostics.BlockObjectName,
            SelectedCropTargetComponentCount = selectedCropDiagnostics.ComponentCount,
            SelectedCropTargetComponentTypes = selectedCropDiagnostics.ComponentTypes,
            SelectedCropTargetOccupiedCellCount = selectedCropDiagnostics.OccupiedCellCount,
            SelectedCropTargetOccupiedInGridCellCount = selectedCropDiagnostics.OccupiedInGridCellCount,
            SelectedCropTargetYieldDebug = selectedCropDiagnostics.YieldDebug,
            SelectedCropTargetFailureReason = selectedCropDiagnostics.FailureReason,
            LastDeltaConsumerCropBurnConsideredTargetCount = deltaConsumerSummary.CropBurnConsideredTargetCount,
            LastDeltaConsumerCropBurnBurnableTargetCount = deltaConsumerSummary.CropBurnBurnableTargetCount,
            LastDeltaConsumerCropBurnYieldLost = deltaConsumerSummary.CropBurnYieldLost,
            LastDeltaConsumerCropBurnKilledCropCount = deltaConsumerSummary.CropBurnKilledCropCount,
            LastDeltaConsumerCropBurnVisualStateUpdateCount = deltaConsumerSummary.CropBurnVisualStateUpdateCount,
            LastDeltaConsumerCropBurnCoalescedCellCount = deltaConsumerSummary.CropBurnCoalescedCellCount,
            LastDeltaConsumerCropBurnUnmappedTargetCount = deltaConsumerSummary.CropBurnUnmappedTargetCount,
            LastDeltaConsumerCropBurnUnknownHarvestResourceCount = deltaConsumerSummary.CropBurnUnknownHarvestResourceCount,
            LastDeltaConsumerCropBurnNonBurnableTargetCount = deltaConsumerSummary.CropBurnNonBurnableTargetCount,
            LastDeltaConsumerCropBurnFailedConsequenceCount = deltaConsumerSummary.CropBurnFailedConsequenceCount,
            LastDeltaConsumerTreeBurnConsideredTargetCount = deltaConsumerSummary.TreeBurnConsideredTargetCount,
            LastDeltaConsumerTreeBurnBurnableTargetCount = deltaConsumerSummary.TreeBurnBurnableTargetCount,
            LastDeltaConsumerTreeBurnYieldLost = deltaConsumerSummary.TreeBurnYieldLost,
            LastDeltaConsumerTreeBurnKilledTreeCount = deltaConsumerSummary.TreeBurnKilledTreeCount,
            LastDeltaConsumerTreeBurnVisualStateUpdateCount = deltaConsumerSummary.TreeBurnVisualStateUpdateCount,
            LastDeltaConsumerTreeBurnCoalescedCellCount = deltaConsumerSummary.TreeBurnCoalescedCellCount,
            LastDeltaConsumerTreeBurnUnmappedTargetCount = deltaConsumerSummary.TreeBurnUnmappedTargetCount,
            LastDeltaConsumerTreeBurnUnknownCuttableResourceCount = deltaConsumerSummary.TreeBurnUnknownCuttableResourceCount,
            LastDeltaConsumerTreeBurnNonBurnableTargetCount = deltaConsumerSummary.TreeBurnNonBurnableTargetCount,
            LastDeltaConsumerTreeBurnFailedConsequenceCount = deltaConsumerSummary.TreeBurnFailedConsequenceCount,
            LastDeltaConsumerStructureBurnDamageRollbackConsideredDeltaCount = deltaConsumerSummary.StructureBurnDamageRollbackConsideredDeltaCount,
            LastDeltaConsumerStructureBurnDamageRollbackMatchedStructureCellCount = deltaConsumerSummary.StructureBurnDamageRollbackMatchedStructureCellCount,
            LastDeltaConsumerStructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount = deltaConsumerSummary.StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount,
            LastDeltaConsumerStructureBurnDamageRollbackZeroBurnableCapacityTargetCount = deltaConsumerSummary.StructureBurnDamageRollbackZeroBurnableCapacityTargetCount,
            LastDeltaConsumerStructureBurnDamageRollbackMaterialValueLost = deltaConsumerSummary.StructureBurnDamageRollbackMaterialValueLost,
            LastDeltaConsumerStructureBurnDamageRollbackClosedStructureCount = deltaConsumerSummary.StructureBurnDamageRollbackClosedStructureCount,
            LastDeltaConsumerStructureBurnDamageRollbackRepairBlockedCount = deltaConsumerSummary.StructureBurnDamageRollbackRepairBlockedCount,
            LastDeltaConsumerStructureBurnDamageRollbackRepairEligibleCount = deltaConsumerSummary.StructureBurnDamageRollbackRepairEligibleCount,
            LastDeltaConsumerStructureBurnDamageRollbackScorchedStageCount = deltaConsumerSummary.StructureBurnDamageRollbackScorchedStageCount,
            LastDeltaConsumerStructureBurnDamageRollbackPartialConstructionStageCount = deltaConsumerSummary.StructureBurnDamageRollbackPartialConstructionStageCount,
            LastDeltaConsumerStructureBurnDamageRollbackUnfinishedStageCount = deltaConsumerSummary.StructureBurnDamageRollbackUnfinishedStageCount,
            LastDeltaConsumerStructureBurnDamageRollbackVisualRollbackAppliedCount = deltaConsumerSummary.StructureBurnDamageRollbackVisualRollbackAppliedCount,
            LastDeltaConsumerStructureBurnDamageRollbackConstructionPhaseEnteredCount = deltaConsumerSummary.StructureBurnDamageRollbackConstructionPhaseEnteredCount,
            LastDeltaConsumerStructureBurnDamageRollbackTotalDamageApplied = deltaConsumerSummary.StructureBurnDamageRollbackTotalDamageApplied,
            LastDeltaConsumerBurnDamageConsideredCellCount = deltaConsumerSummary.BurnDamageConsideredCellCount,
            LastDeltaConsumerBurnDamageDamageCandidateCellCount = deltaConsumerSummary.BurnDamageDamageCandidateCellCount,
            LastDeltaConsumerBurnDamageResolvedTargetCellCount = deltaConsumerSummary.BurnDamageResolvedTargetCellCount,
            LastDeltaConsumerBurnDamageUnresolvedCellCount = deltaConsumerSummary.BurnDamageUnresolvedCellCount,
            LastDeltaConsumerBurnDamageDuplicateCellSuppressedCount = deltaConsumerSummary.BurnDamageDuplicateCellSuppressedCount,
            LastDeltaConsumerBurnDamageAppliedTargetCount = deltaConsumerSummary.BurnDamageAppliedTargetCount,
            LastDeltaConsumerBurnDamageTotalDamageApplied = deltaConsumerSummary.BurnDamageTotalDamageApplied,
            LastDeltaConsumerBurnDamagePersistenceWriteCount = deltaConsumerSummary.BurnDamagePersistenceWriteCount,
            LastPositiveBuildingBurnoutAppliedTick = fireSystem.LastPositiveBuildingBurnoutAppliedTick,
            LastPositiveBuildingBurnoutAppliedCount = fireSystem.LastPositiveBuildingBurnoutAppliedCount,
            LastPositiveBurnDamageAppliedTick = fireSystem.LastPositiveBurnDamageAppliedTick,
            LastPositiveBurnDamageAppliedTargetCount = fireSystem.LastPositiveBurnDamageAppliedTargetCount,
            LastPositiveBurnDamageTotalDamageApplied = fireSystem.LastPositiveBurnDamageTotalDamageApplied,
            LastPositiveStructureBurnDamageRollbackTick = fireSystem.LastPositiveStructureBurnDamageRollbackTick,
            LastPositiveStructureBurnDamageRollbackUnfinishedStageCount = fireSystem.LastPositiveStructureBurnDamageRollbackUnfinishedStageCount,
            LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount = fireSystem.LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount,
            LastPositiveStructureBurnDamageRollbackTotalDamageApplied = fireSystem.LastPositiveStructureBurnDamageRollbackTotalDamageApplied,
            LastDeltaConsumerStoredGoodBurnConsideredDeltaCount = deltaConsumerSummary.StoredGoodBurnConsideredDeltaCount,
            LastDeltaConsumerStoredGoodBurnMatchedStorageCellCount = deltaConsumerSummary.StoredGoodBurnMatchedStorageCellCount,
            LastDeltaConsumerStoredGoodBurnDuplicateStorageTargetSuppressedCount = deltaConsumerSummary.StoredGoodBurnDuplicateStorageTargetSuppressedCount,
            LastDeltaConsumerStoredGoodBurnableStackCount = deltaConsumerSummary.StoredGoodBurnableStackCount,
            LastDeltaConsumerStoredGoodBurnDestroyedItemCount = deltaConsumerSummary.StoredGoodBurnDestroyedItemCount,
            LastDeltaConsumerStoredGoodBurnHazardousGoodCount = deltaConsumerSummary.StoredGoodBurnHazardousGoodCount,
            LastDeltaConsumerStoredGoodBurnUnknownResourceCount = deltaConsumerSummary.StoredGoodBurnUnknownResourceCount,
            LastDeltaConsumerStoredGoodBurnSkippedNonBurnableItemCount = deltaConsumerSummary.StoredGoodBurnSkippedNonBurnableItemCount,
            LastDeltaConsumerExplosiveInfrastructureConsideredDeltaCount = deltaConsumerSummary.ExplosiveInfrastructureConsideredDeltaCount,
            LastDeltaConsumerExplosiveInfrastructureMatchedTargetCellCount = deltaConsumerSummary.ExplosiveInfrastructureMatchedTargetCellCount,
            LastDeltaConsumerExplosiveInfrastructureDuplicateTargetSuppressedCount = deltaConsumerSummary.ExplosiveInfrastructureDuplicateTargetSuppressedCount,
            LastDeltaConsumerExplosiveInfrastructureArmedTargetCount = deltaConsumerSummary.ExplosiveInfrastructureArmedTargetCount,
            LastDeltaConsumerExplosiveInfrastructureTriggeredTargetCount = deltaConsumerSummary.ExplosiveInfrastructureTriggeredTargetCount,
            LastDeltaConsumerExplosiveInfrastructureNativeTriggeredTargetCount = deltaConsumerSummary.ExplosiveInfrastructureNativeTriggeredTargetCount,
            LastDeltaConsumerExplosiveInfrastructureHeatPulseCellCount = deltaConsumerSummary.ExplosiveInfrastructureHeatPulseCellCount,
            LastDeltaConsumerExplosiveInfrastructureSkippedSettingDisabledCount = deltaConsumerSummary.ExplosiveInfrastructureSkippedSettingDisabledCount,
            LastDeltaConsumerExplosiveInfrastructureSkippedAlreadyTriggeredCount = deltaConsumerSummary.ExplosiveInfrastructureSkippedAlreadyTriggeredCount,
            LastDeltaConsumerExplosiveInfrastructureLastTriggeredDepth = deltaConsumerSummary.ExplosiveInfrastructureLastTriggeredDepth,
            LastDeltaConsumerDetonatorFireSafetyConsideredDeltaCount = deltaConsumerSummary.DetonatorFireSafetyConsideredDeltaCount,
            LastDeltaConsumerDetonatorFireSafetyMatchedTargetCellCount = deltaConsumerSummary.DetonatorFireSafetyMatchedTargetCellCount,
            LastDeltaConsumerDetonatorFireSafetyDuplicateTargetSuppressedCount = deltaConsumerSummary.DetonatorFireSafetyDuplicateTargetSuppressedCount,
            LastDeltaConsumerDetonatorFireSafetyDisabledTargetCount = deltaConsumerSummary.DetonatorFireSafetyDisabledTargetCount,
            LastDeltaConsumerDetonatorFireSafetyArmedTargetCount = deltaConsumerSummary.DetonatorFireSafetyArmedTargetCount,
            LastDeltaConsumerDetonatorFireSafetySkippedSettingDisabledCount = deltaConsumerSummary.DetonatorFireSafetySkippedSettingDisabledCount,
            LastDeltaConsumerDetonatorFireSafetyRecoverabilityPreservedCount = deltaConsumerSummary.DetonatorFireSafetyRecoverabilityPreservedCount,
            LastDeltaConsumerDetonatorFireSafetyRecoverabilityUnknownCount = deltaConsumerSummary.DetonatorFireSafetyRecoverabilityUnknownCount,
            LastDeltaConsumerTunnelFireConsideredDeltaCount = deltaConsumerSummary.TunnelFireConsideredDeltaCount,
            LastDeltaConsumerTunnelFireMatchedTargetCellCount = deltaConsumerSummary.TunnelFireMatchedTargetCellCount,
            LastDeltaConsumerTunnelFireDuplicateTargetSuppressedCount = deltaConsumerSummary.TunnelFireDuplicateTargetSuppressedCount,
            LastDeltaConsumerTunnelFireUnstableTargetCount = deltaConsumerSummary.TunnelFireUnstableTargetCount,
            LastDeltaConsumerTunnelFireNativeExplodeAttemptedCount = deltaConsumerSummary.TunnelFireNativeExplodeAttemptedCount,
            LastDeltaConsumerTunnelFireNativeExplodeAppliedCount = deltaConsumerSummary.TunnelFireNativeExplodeAppliedCount,
            LastDeltaConsumerTunnelFireDestructionDeferredCount = deltaConsumerSummary.TunnelFireDestructionDeferredCount,
            LastDeltaConsumerTunnelFireSkippedSettingDisabledCount = deltaConsumerSummary.TunnelFireSkippedSettingDisabledCount,
            LastDeltaConsumerTunnelFireRecoverabilityPreservedCount = deltaConsumerSummary.TunnelFireRecoverabilityPreservedCount,
            LastDeltaConsumerTunnelFireRecoverabilityUnknownCount = deltaConsumerSummary.TunnelFireRecoverabilityUnknownCount,
            LastDeltaConsumerPathInfrastructureConsideredDeltaCount = deltaConsumerSummary.PathInfrastructureConsideredDeltaCount,
            LastDeltaConsumerPathInfrastructureMatchedTargetCellCount = deltaConsumerSummary.PathInfrastructureMatchedTargetCellCount,
            LastDeltaConsumerPathInfrastructureDuplicateTargetSuppressedCount = deltaConsumerSummary.PathInfrastructureDuplicateTargetSuppressedCount,
            LastDeltaConsumerPathInfrastructureZeroCostTargetCount = deltaConsumerSummary.PathInfrastructureZeroCostTargetCount,
            LastDeltaConsumerPathInfrastructureDamagedTargetCount = deltaConsumerSummary.PathInfrastructureDamagedTargetCount,
            LastDeltaConsumerPathInfrastructureBlockedTargetCount = deltaConsumerSummary.PathInfrastructureBlockedTargetCount,
            LastDeltaConsumerPathInfrastructureRepairEligibleTargetCount = deltaConsumerSummary.PathInfrastructureRepairEligibleTargetCount,
            LastDeltaConsumerPathInfrastructureTotalDamageApplied = deltaConsumerSummary.PathInfrastructureTotalDamageApplied,
            LastDeltaConsumerPowerInfrastructureConsideredDeltaCount = deltaConsumerSummary.PowerInfrastructureConsideredDeltaCount,
            LastDeltaConsumerPowerInfrastructureMatchedTargetCellCount = deltaConsumerSummary.PowerInfrastructureMatchedTargetCellCount,
            LastDeltaConsumerPowerInfrastructureDuplicateTargetSuppressedCount = deltaConsumerSummary.PowerInfrastructureDuplicateTargetSuppressedCount,
            LastDeltaConsumerPowerInfrastructureMetalOnlyNoOpTargetCount = deltaConsumerSummary.PowerInfrastructureMetalOnlyNoOpTargetCount,
            LastDeltaConsumerPowerInfrastructureDamagedTargetCount = deltaConsumerSummary.PowerInfrastructureDamagedTargetCount,
            LastDeltaConsumerPowerInfrastructureDisabledOrDisconnectedTargetCount = deltaConsumerSummary.PowerInfrastructureDisabledOrDisconnectedTargetCount,
            LastDeltaConsumerPowerInfrastructureRepairEligibleTargetCount = deltaConsumerSummary.PowerInfrastructureRepairEligibleTargetCount,
            LastDeltaConsumerPowerInfrastructureTotalDamageApplied = deltaConsumerSummary.PowerInfrastructureTotalDamageApplied,
            LastDeltaConsumerWaterInfrastructureConsideredDeltaCount = deltaConsumerSummary.WaterInfrastructureConsideredDeltaCount,
            LastDeltaConsumerWaterInfrastructureMatchedTargetCellCount = deltaConsumerSummary.WaterInfrastructureMatchedTargetCellCount,
            LastDeltaConsumerWaterInfrastructureDuplicateTargetSuppressedCount = deltaConsumerSummary.WaterInfrastructureDuplicateTargetSuppressedCount,
            LastDeltaConsumerWaterInfrastructureInertMaterialNoOpTargetCount = deltaConsumerSummary.WaterInfrastructureInertMaterialNoOpTargetCount,
            LastDeltaConsumerWaterInfrastructureDifficultToBurnNoOpTargetCount = deltaConsumerSummary.WaterInfrastructureDifficultToBurnNoOpTargetCount,
            LastDeltaConsumerWaterInfrastructureBurnableMaterialValue = deltaConsumerSummary.WaterInfrastructureBurnableMaterialValue,
            LastDeltaConsumerWaterInfrastructureDamagedTargetCount = deltaConsumerSummary.WaterInfrastructureDamagedTargetCount,
            LastDeltaConsumerWaterInfrastructureWaterStateMutationAttemptCount = deltaConsumerSummary.WaterInfrastructureWaterStateMutationAttemptCount,
            LastDeltaConsumerWaterInfrastructureRepairEligibleTargetCount = deltaConsumerSummary.WaterInfrastructureRepairEligibleTargetCount,
            LastDeltaConsumerWaterInfrastructureTotalDamageApplied = deltaConsumerSummary.WaterInfrastructureTotalDamageApplied,
            AshFieldEntries = ash.Entries,
            AshFieldFertileCells = ash.Field.FertileAshCellCount,
            AshFieldSpentCells = ash.Field.SpentAshCellCount,
            AshFieldTaintedCells = ash.Field.TaintedAshCellCount,
            AshFieldContaminatedBurnSources = ash.Field.ContaminatedBurnSourceCellCount,
            AshFieldContaminatedAffectedCells = ash.Field.ContaminatedAffectedCellCount,
            AshFieldGrowthCandidateCells = ash.Field.GrowthCandidateCellCount,
            AshFieldGrowthAppliedGrowables = ash.Field.GrowthAppliedGrowableCount,
            AshFieldGrowthSkippedTaintedCells = ash.Field.GrowthSkippedTaintedCellCount,
            AshFieldGrowthFailedApplications = ash.Field.GrowthFailedConsequenceCount,
            ContaminationFireContaminatedBurnSources = ash.Field.ContaminatedBurnSourceCellCount,
            ContaminationFireContaminatedAffectedCells = ash.Field.ContaminatedAffectedCellCount,
            ContaminationFireContaminatedAffectedMapCells = contaminationFireSummary.ContaminatedAffectedMapCellCount,
            ContaminationFireBadwaterWaterLikeMapCells = contaminationFireSummary.BadwaterWaterLikeMapCellCount,
            ContaminationFireContaminatedWaterLikeMapCells = contaminationFireSummary.ContaminatedWaterLikeMapCellCount,
            ContaminationFireBadwaterSuppressionInputs = contaminationFireSummary.BadwaterSuppressionInputCellCount,
            ContaminationFireContaminatedWaterSuppressionInputs = contaminationFireSummary.ContaminatedWaterSuppressionInputCellCount,
            ContaminationFireToxicSmokeCells = beaverExposure.ToxicExposureCells,
            ContaminationFireNativeDecontaminationAttempts = contaminationFireSummary.NativeDecontaminationAttemptCount,
            TaintedAshPoisonCandidateCells = ash.Soil.CandidateCellCount,
            TaintedAshPoisonAppliedCells = ash.Soil.AppliedCellCount,
            TaintedAshPoisonOutcome = ash.Soil.Outcome.ToString().ToLowerInvariant(),
            AshWaterWashoutCandidateAshCells = ash.Washout.CandidateAshCellCount,
            AshWaterWashoutCleanAshWashed = ash.Washout.CleanAshWashedCellCount,
            AshWaterWashoutTaintedAshWashed = ash.Washout.TaintedAshWashedCellCount,
            AshWaterWashoutWaterTaintAttempts = ash.Washout.WaterTaintAttemptCount,
            AshWaterWashoutWaterTaintSuccesses = ash.Washout.WaterTaintSuccessCount,
            AshWaterWashoutNoOpCells = ash.Washout.NoOpCellCount,
            FertileAshGathererPosts = ash.Gatherers.Flags,
            FertileAshCollectionCandidateCells = ash.Gatherers.Deposits,
            FertileAshCollectionReachableCells = ash.Gatherers.FlagsNearAsh,
            FertileAshCollectedGoods = ash.CollectedGoods,
            FertileAshCollectionDepletedCells = null, // The receipt reports units removed, not a post-simulation depletion cause.
            FertileAshCollectionSkippedTaintedOrSpentCells = ash.Gatherers.SkippedTaintedOrSpent,
            LastDeltaConsumerAlertCount = deltaConsumerSummary.AlertCount,
            LastPlayerFireAlertTick = presentation.Alerts.LastAlertTick,
            LastPlayerFireAlertStartedFireCount = presentation.Alerts.LastFireStartedCount,
            LastPlayerFireAlertFuelSpentCount = presentation.Alerts.LastFuelSpentCount,
            LastPlayerFireAlertMaxHeat = presentation.Alerts.LastMaxHeat,
            PlayerFireAlertNotificationCount = presentation.Alerts.TotalNotificationCount,
            PlayerFireAlertPresentationFailureCount = presentation.Alerts.PresentationFailureCount,
            PlayerFireAlertNotificationSent = presentation.Alerts.LastNotificationSent,
            LastPlayerFireAlertMessage = presentation.Alerts.LastMessage,
            WorldConsequenceFeedbackSourceEvents = presentation.Alerts.TotalSourceEventCount,
            WorldConsequenceFeedbackCoalescedEvents = presentation.Alerts.TotalCoalescedEventCount,
            WorldConsequenceFeedbackActiveFireEvents = presentation.Alerts.ActiveFireEventCount,
            StructureOnFireEventsReceived = presentation.Alerts.StructureOnFireEventCount,
            StructureOnFireEventsCoalesced = presentation.Alerts.StructureOnFireCoalescedEventCount,
            StructureOnFireNotificationsSent = presentation.Alerts.StructureOnFireNotificationCount,
            StructureOnFireNotificationsThrottled = presentation.Alerts.StructureOnFireNotificationSuppressedThrottleCount,
            StructureOnFirePresentationFailures = presentation.Alerts.StructureOnFirePresentationFailureCount,
            WorldConsequenceFeedbackStructureOnFireEvents = presentation.Alerts.StructureOnFireEventCount,
            WorldConsequenceFeedbackBuildingDamageClosureEvents = presentation.Alerts.BuildingDamageClosureEventCount,
            WorldConsequenceFeedbackPlantCropResourceLossEvents = presentation.Alerts.PlantCropResourceLossEventCount,
            WorldConsequenceFeedbackBeaverDangerDeathEvents = presentation.Alerts.BeaverDangerDeathEventCount,
            WorldConsequenceFeedbackAshAftermathEvents = presentation.Alerts.AshAftermathEventCount,
            WorldConsequenceFeedbackNotifications = presentation.Alerts.TotalNotificationCount,
            WorldConsequenceFeedbackActiveFireNotifications = presentation.Alerts.ActiveFireNotificationCount,
            WorldConsequenceFeedbackStructureOnFireNotifications = presentation.Alerts.StructureOnFireNotificationCount,
            WorldConsequenceFeedbackBuildingDamageClosureNotifications = presentation.Alerts.BuildingDamageClosureNotificationCount,
            WorldConsequenceFeedbackPlantCropResourceLossNotifications = presentation.Alerts.PlantCropResourceLossNotificationCount,
            WorldConsequenceFeedbackBeaverDangerDeathNotifications = presentation.Alerts.BeaverDangerDeathNotificationCount,
            WorldConsequenceFeedbackAshAftermathNotifications = presentation.Alerts.AshAftermathNotificationCount,
            WorldConsequenceFeedbackSuppressedThrottle = presentation.Alerts.NotificationSuppressedThrottleCount,
            WorldConsequenceFeedbackPresentationFailures = presentation.Alerts.PresentationFailureCount,
            WorldConsequenceFeedbackLogOnlyFallbacks = presentation.Alerts.LogOnlyFallbackCount,
            WorldConsequenceFeedbackNotificationSent = presentation.Alerts.LastNotificationSent,
            WorldConsequenceFeedbackNotificationSuppressed = presentation.Alerts.LastNotificationSuppressed,
            WorldConsequenceFeedbackPrimaryClass = presentation.Alerts.LastPrimaryClass.ToString().ToLowerInvariant(),
            VisualFieldSurfaceBound = visualFieldSurfaceState.IsBound,
            VisualFieldSurfaceCellCount = visualFieldSurfaceState.CellCount,
            VisualFieldSurfaceLastUpdatedTick = visualFieldSurfaceState.LastUpdatedTick,
            SmokeHeightSmokeCellCount = presentation.SmokeHeight.SmokeCellCount,
            SmokeHeightGroundContactSmokeCellCount = presentation.SmokeHeight.GroundContactSmokeCellCount,
            SmokeHeightAbsoluteGroundSmokeCellCount = presentation.SmokeHeight.AbsoluteGroundSmokeCellCount,
            SmokeHeightNearBottomSmokeCellCount = presentation.SmokeHeight.NearBottomSmokeCellCount,
            SmokeHeightLowestSmokeZ = presentation.SmokeHeight.LowestSmokeZ,
            SmokeHeightHighestSmokeZ = presentation.SmokeHeight.HighestSmokeZ,
            SmokeHeightPeakSmoke = presentation.SmokeHeight.PeakSmoke,
            SmokeHeightSmokeCellCountAtLowestZ = presentation.SmokeHeight.SmokeCellCountAtLowestZ,
            SmokeHeightContaminatedSmokeCellCount = presentation.SmokeHeight.ContaminatedSmokeCellCount,
            SmokeHeightSourceSmokeCellCount = presentation.SmokeHeight.SourceSmokeCellCount,
            SmokeHeightNonSourceSmokeCellCount = presentation.SmokeHeight.NonSourceSmokeCellCount,
            SmokeHeightNonSourceGroundContactSmokeCellCount = presentation.SmokeHeight.NonSourceGroundContactSmokeCellCount,
            SmokeHeightMaxNonSourceSmokeDistanceFromSource = presentation.SmokeHeight.MaxNonSourceSmokeDistanceFromSource,
            GpuFieldRendererEnabled = presentation.Renderer.RendererEnabled,
            GpuFieldRendererMaterialReady = presentation.Renderer.MaterialReady,
            GpuFieldRendererSurfaceBound = presentation.Renderer.VisualFieldSurfaceBound,
            GpuFieldRendererVisibleRegionCount = presentation.Renderer.VisibleRegionCount,
            GpuFieldRendererUpdatedRegionCount = presentation.Renderer.UpdatedRegionCount,
            GpuFieldRendererLastNonZeroUpdatedRegionCount = presentation.Renderer.LastNonZeroUpdatedRegionCount,
            GpuFieldRendererLastNonZeroUpdatedRegionTick = presentation.Renderer.LastNonZeroUpdatedRegionTick,
            GpuFieldRendererMaxUpdatedRegionCount = presentation.Renderer.MaxUpdatedRegionCount,
            GpuFieldRendererDroppedRegionCount = presentation.Renderer.DroppedRegionCount,
            GpuFieldRendererInvisibleRegionCount = presentation.Renderer.InvisibleRegionCount,
            GpuFieldRendererMaterialFailureCount = presentation.Renderer.MaterialFailureCount,
            GpuFieldRendererLastUpdatedTick = presentation.Renderer.LastUpdatedTick,
            BeaverFieldExposureAvailable = beaverExposure.IsAvailable,
            BeaverFieldExposureSampledBeavers = beaverExposure.SampledBeavers,
            BeaverFieldExposureExposedBeavers = beaverExposure.ExposedBeavers,
            BeaverFieldExposureRespiratoryCells = beaverExposure.RespiratoryExposureCells,
            BeaverFieldExposureBurnCells = beaverExposure.BurnExposureCells,
            BeaverFieldExposureContaminatedSmokeCells = beaverExposure.ContaminatedSmokeCells,
            BeaverFieldExposureToxicCells = beaverExposure.ToxicExposureCells,
            BeaverFieldExposureSteamCells = beaverExposure.SteamCells,
            BeaverFieldExposureTaintedAftermathCells = beaverExposure.TaintedAftermathCells,
            BeaverFieldExposureSkippedNoPositionApi = beaverExposure.SkippedNoPositionApi,
            BeaverFieldExposureSkippedBoundedSampling = beaverExposure.SkippedBoundedSampling,
            BeaverFieldExposureUnavailableReason = beaverExposure.UnavailableReason,
            BeaverFieldBehaviorDispatcherEnabled = beaverFieldBehaviorCounters.DispatcherEnabled,
            BeaverFieldBehaviorTrackedBeavers = beaverFieldBehaviorCounters.TrackedBeaverCount,
            BeaverFieldBehaviorDecisionsEvaluated = beaverFieldBehaviorCounters.DecisionsEvaluated,
            BeaverFieldBehaviorSmokeDecisionsApplied = beaverFieldBehaviorCounters.SmokeDecisionsApplied,
            BeaverFieldBehaviorToxicSmokeDecisionsApplied = beaverFieldBehaviorCounters.ToxicSmokeDecisionsApplied,
            BeaverFieldBehaviorFireHeatDecisionsApplied = beaverFieldBehaviorCounters.FireHeatDecisionsApplied,
            BeaverFieldBehaviorNoOpDecisionsApplied = beaverFieldBehaviorCounters.NoOpDecisionsApplied,
            BeaverFieldBehaviorDecisionsSkippedCooldown = beaverFieldBehaviorCounters.DecisionsSkippedCooldown,
            BeaverFieldBehaviorDecisionsSkippedBatch = beaverFieldBehaviorCounters.DecisionsSkippedBatch,
            BeaverFieldBehaviorFailedDecisions = beaverFieldBehaviorCounters.FailedDecisions,
            BeaverFieldBehaviorUnsupportedDecisions = beaverFieldBehaviorCounters.UnsupportedDecisions,
            BeaverFieldBehaviorRecoveryActions = beaverFieldBehaviorCounters.RecoveryActions,
            BeaverFieldBehaviorSmokeExposedSamples = beaverFieldBehaviorCounters.SmokeExposedSamples,
            BeaverFieldBehaviorSmokeExposureAccumulatedSamples = beaverFieldBehaviorCounters.SmokeExposureAccumulatedSamples,
            BeaverFieldBehaviorSmokeCoughingEntered = beaverFieldBehaviorCounters.SmokeCoughingEntered,
            BeaverFieldBehaviorSmokeCoughingRecovered = beaverFieldBehaviorCounters.SmokeCoughingRecovered,
            BeaverFieldBehaviorSmokeCoughingSlowdownsApplied = beaverFieldBehaviorCounters.SmokeCoughingSlowdownsApplied,
            BeaverFieldBehaviorSmokeCoughingSlowdownsRecovered = beaverFieldBehaviorCounters.SmokeCoughingSlowdownsRecovered,
            BeaverFieldBehaviorSmokeRecoveryDecays = beaverFieldBehaviorCounters.SmokeRecoveryDecays,
            BeaverFieldBehaviorSmokeChokingSlowdownsApplied = beaverFieldBehaviorCounters.SmokeChokingSlowdownsApplied,
            BeaverFieldBehaviorSmokeChokingSlowdownsRecovered = beaverFieldBehaviorCounters.SmokeChokingSlowdownsRecovered,
            BeaverFieldBehaviorToxicSmokeExposedBeavers = beaverFieldBehaviorCounters.ToxicSmokeExposedBeavers,
            BeaverFieldBehaviorToxicSmokeExposureAccumulatedSamples =
                beaverFieldBehaviorCounters.ToxicSmokeExposureAccumulatedSamples,
            BeaverFieldBehaviorToxicSmokeRecoveryDecays = beaverFieldBehaviorCounters.ToxicSmokeRecoveryDecays,
            BeaverFieldBehaviorFireHeatExposedBeavers = beaverFieldBehaviorCounters.FireHeatExposedBeavers,
            BeaverFieldBehaviorFireHeatActiveFlameContacts = beaverFieldBehaviorCounters.FireHeatActiveFlameContacts,
            BeaverFieldBehaviorFireHeatRecoveryDecays = beaverFieldBehaviorCounters.FireHeatRecoveryDecays,
            BeaverFieldBehaviorPersistenceSaves = beaverFieldBehaviorCounters.PersistenceSaveCount,
            BeaverFieldBehaviorPersistenceLoads = beaverFieldBehaviorCounters.PersistenceLoadCount,
            BeaverFieldBehaviorLastDecisionTick = beaverFieldBehaviorCounters.LastDecisionTick,
            BurnDurationProofTarget = burnDurationProof.Target,
            BurnDurationProofTargetIndex = burnDurationProof.CellIndex,
            BurnDurationProofTargetX = burnDurationProof.X,
            BurnDurationProofTargetY = burnDurationProof.Y,
            BurnDurationProofTargetZ = burnDurationProof.Z,
            BurnDurationProofInitialFuel = burnDurationProof.InitialFuel,
            BurnDurationProofQueuedTick = burnDurationProof.QueuedTick,
            BurnDurationProofBurnStartTick = burnDurationProof.BurnStartTick,
            BurnDurationProofDepletionTick = burnDurationProof.DepletionTick,
            BurnDurationProofElapsedBurnTicks = burnDurationProof.ElapsedBurnTicks,
            BurnDurationProofTimeoutTicks = burnDurationProof.TimeoutTicks,
            BurnDurationProofSustainedHeatTicks = burnDurationProof.SustainedHeatTicks,
            BurnDurationProofSustainedHeatAppliedTicks = burnDurationProof.SustainedHeatAppliedTicks,
            BurnDurationProofSustainedHeatComplete = burnDurationProof.SustainedHeatComplete,
            BurnDurationProofTimedOut = burnDurationProof.TimedOut,
            BurnDurationProofStatus = burnDurationProof.Status,
            PersistentRestoreNoLiveFuelCellsCleared = fireSystem.LastPersistentRestoreNoLiveFuelCellsCleared
        };
    }

    public TimberbornQaAshCellProbeResult InspectAshCell(int cellIndex)
    {
        if (_runtime.FireSystem is not { IsInitialized: true } fireSystem ||
            fireSystem.Width is null ||
            fireSystem.Height is null ||
            fireSystem.Depth is null)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        FireGrid grid = new(fireSystem.Width.Value, fireSystem.Height.Value, fireSystem.Depth.Value);
        if (cellIndex < 0 || cellIndex >= grid.CellCount)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        TimberbornFireSimPersistenceSnapshot? snapshot = fireSystem.CapturePersistentFireSimState();
        if (snapshot?.TransportFields is not { Count: > 0 } transportFields ||
            cellIndex >= transportFields.Count)
        {
            return InvalidAshCellProbeResult(cellIndex);
        }

        uint packedTransport = transportFields[cellIndex];
        WildfireTransportFieldState transport = WildfireTransportFieldState.Unpack(packedTransport);
        (int x, int y, int z) = grid.FromIndex(cellIndex);
        bool hasEntry = _runtime.TryReadAsh(cellIndex, out TimberbornAshFieldEntry entry);

        return new TimberbornQaAshCellProbeResult(
            cellIndex,
            IsValid: true,
            X: x,
            Y: y,
            Z: z,
            PackedTransport: packedTransport,
            Steam: transport.Steam,
            Smoke: transport.Smoke,
            SmokeContamination: transport.SmokeContamination,
            Ash: transport.Ash,
            AshContamination: transport.AshContamination,
            Source: transport.Source,
            ReadModelPresent: hasEntry,
            ReadModelStrength: hasEntry ? entry.Strength : null,
            ReadModelQuality: hasEntry ? entry.Quality.ToString() : null);
    }

    private static TimberbornQaAshCellProbeResult InvalidAshCellProbeResult(int cellIndex)
    {
        return new TimberbornQaAshCellProbeResult(
            cellIndex,
            IsValid: false,
            X: null,
            Y: null,
            Z: null,
            PackedTransport: null,
            Steam: null,
            Smoke: null,
            SmokeContamination: null,
            Ash: null,
            AshContamination: null,
            Source: false,
            ReadModelPresent: false,
            ReadModelStrength: null,
            ReadModelQuality: null);
    }
}
