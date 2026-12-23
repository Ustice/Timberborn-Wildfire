using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// These internal initializers copy readings into the public protocol fields.
// No extra data is stored, so equality, cloning and the public constructor
// still describe exactly one flat report.
public sealed partial record TimberbornQaCommandState
{
    internal RuntimeOverview World
    {
        init
        {
            IsGameContextRuntimeLoaded = value.Loaded;
            WildfireEnabled = value.Settings.IsWildfireEnabled;
            VisualIntensityPercent = value.Settings.VisualIntensityPercent;
            VisualDebugVisibility = value.Settings.VisualDebugVisibility.ToString().ToLowerInvariant();
            VisualDebugOverlayEnabled = value.Settings.IsVisualDebugOverlayEnabled;
            CompatibilityProbeStatus = value.Compatibility.StatusToken;
            CompatibilityProbeDegraded = value.Compatibility.IsDegraded;
            CompatibilityProbeRequiredPassed = value.Compatibility.PassedRequiredProbeCount;
            CompatibilityProbeRequiredTotal = value.Compatibility.RequiredProbeCount;
            CompatibilityProbeOptionalPassed = value.Compatibility.PassedOptionalProbeCount;
            CompatibilityProbeOptionalTotal = value.Compatibility.OptionalProbeCount;
            CompatibilityProbeDegradedFeatures = value.Compatibility.DegradedFeatureToken;
            FireSimPresetName = value.Preset.Name;
            FireSimPresetIgnitionPoint = value.Preset.Parameters.IgnitionPoint;
            FireSimPresetWaterIgnitionPenalty = value.Preset.Parameters.FireWaterIgnitionPenalty;
            FireSimPresetFuelHeatWeight = value.Preset.Parameters.FireFuelHeatWeight;
            FireSimPresetFuelBurnDownNumerator = value.Preset.Parameters.FireFuelBurnDownPressureNumerator;
            FireSimPresetFuelBurnDownDenominator = value.Preset.Parameters.FireFuelBurnDownPressureDenominator;
            SustainedIgnitionDispatchTicks = value.Preset.SustainedIgnitionDispatchTicks;
            WorldImportTotalSources = value.Import?.TotalSources;
            WorldImportTerrainSources = value.Import?.Count(WildfireMaterialClass.Terrain);
            WorldImportVegetationSources = value.Import?.Count(WildfireMaterialClass.Vegetation);
            WorldImportTreeSources = value.Import?.Count(WildfireMaterialClass.Tree);
            WorldImportCropSources = value.Import?.Count(WildfireMaterialClass.Crop);
            WorldImportBuildingSources = value.Import?.Count(WildfireMaterialClass.Building);
            WorldImportStorageSources = value.Import?.Count(WildfireMaterialClass.Storage);
            WorldImportInfrastructureSources = value.Import?.Count(WildfireMaterialClass.Infrastructure);
            WorldImportWaterSources = value.Import?.Count(WildfireMaterialClass.Water);
            WorldImportBadwaterSources = value.Import?.Count(WildfireMaterialClass.Badwater);
            WorldImportResolvedEmptyCells = value.Import?.ResolvedCount(WildfireMaterialClass.Empty);
            WorldImportResolvedTerrainCells = value.Import?.ResolvedCount(WildfireMaterialClass.Terrain);
            WorldImportResolvedVegetationCells = value.Import?.ResolvedCount(WildfireMaterialClass.Vegetation);
            WorldImportResolvedTreeCells = value.Import?.ResolvedCount(WildfireMaterialClass.Tree);
            WorldImportResolvedCropCells = value.Import?.ResolvedCount(WildfireMaterialClass.Crop);
            WorldImportResolvedBuildingCells = value.Import?.ResolvedCount(WildfireMaterialClass.Building);
            WorldImportResolvedStorageCells = value.Import?.ResolvedCount(WildfireMaterialClass.Storage);
            WorldImportResolvedInfrastructureCells = value.Import?.ResolvedCount(WildfireMaterialClass.Infrastructure);
            WorldImportResolvedWaterCells = value.Import?.ResolvedCount(WildfireMaterialClass.Water);
            WorldImportResolvedBadwaterCells = value.Import?.ResolvedCount(WildfireMaterialClass.Badwater);
        }
    }

    internal TimberbornFireDeltaConsumerSummary Dispatch
    {
        init
        {
            LastDeltaConsumerChangedCellCount = value.ChangedCellCount;
            LastDeltaConsumerDebugVisualUpdatedCellCount = value.DebugVisualUpdatedCellCount;

            LastDeltaConsumerStartedBurningCount = value.StartedBurningCount;
            LastDeltaConsumerFuelDepletedCount = value.FuelDepletedCount;
            LastDeltaConsumerWaterChangedCount = value.WaterChangedCount;

            LastDeltaConsumerVisualEffectEventCount = value.VisualEffectEventCount;
            LastDeltaConsumerVisualEffectFailureCount = value.VisualEffectFailureCount;
            LastDeltaConsumerGameplayConsequenceCount = value.GameplayConsequenceCount;
            LastDeltaConsumerBuildingBurnoutConsideredDeltaCount = value.BuildingBurnoutConsideredDeltaCount;
            LastDeltaConsumerBuildingBurnoutMatchedCellCount = value.BuildingBurnoutMatchedCellCount;
            LastDeltaConsumerBuildingBurnoutAppliedConsequenceCount = value.BuildingBurnoutAppliedConsequenceCount;

            LastDeltaConsumerCropBurnConsideredTargetCount = value.CropBurnConsideredTargetCount;
            LastDeltaConsumerCropBurnBurnableTargetCount = value.CropBurnBurnableTargetCount;
            LastDeltaConsumerCropBurnYieldLost = value.CropBurnYieldLost;
            LastDeltaConsumerCropBurnKilledCropCount = value.CropBurnKilledCropCount;
            LastDeltaConsumerCropBurnVisualStateUpdateCount = value.CropBurnVisualStateUpdateCount;
            LastDeltaConsumerCropBurnCoalescedCellCount = value.CropBurnCoalescedCellCount;
            LastDeltaConsumerCropBurnUnmappedTargetCount = value.CropBurnUnmappedTargetCount;
            LastDeltaConsumerCropBurnUnknownHarvestResourceCount = value.CropBurnUnknownHarvestResourceCount;
            LastDeltaConsumerCropBurnNonBurnableTargetCount = value.CropBurnNonBurnableTargetCount;
            LastDeltaConsumerCropBurnFailedConsequenceCount = value.CropBurnFailedConsequenceCount;

            LastDeltaConsumerTreeBurnConsideredTargetCount = value.TreeBurnConsideredTargetCount;
            LastDeltaConsumerTreeBurnBurnableTargetCount = value.TreeBurnBurnableTargetCount;
            LastDeltaConsumerTreeBurnYieldLost = value.TreeBurnYieldLost;
            LastDeltaConsumerTreeBurnKilledTreeCount = value.TreeBurnKilledTreeCount;
            LastDeltaConsumerTreeBurnVisualStateUpdateCount = value.TreeBurnVisualStateUpdateCount;
            LastDeltaConsumerTreeBurnCoalescedCellCount = value.TreeBurnCoalescedCellCount;
            LastDeltaConsumerTreeBurnUnmappedTargetCount = value.TreeBurnUnmappedTargetCount;
            LastDeltaConsumerTreeBurnUnknownCuttableResourceCount = value.TreeBurnUnknownCuttableResourceCount;
            LastDeltaConsumerTreeBurnNonBurnableTargetCount = value.TreeBurnNonBurnableTargetCount;
            LastDeltaConsumerTreeBurnFailedConsequenceCount = value.TreeBurnFailedConsequenceCount;

            LastDeltaConsumerStructureBurnDamageRollbackConsideredDeltaCount = value.StructureBurnDamageRollbackConsideredDeltaCount;
            LastDeltaConsumerStructureBurnDamageRollbackMatchedStructureCellCount = value.StructureBurnDamageRollbackMatchedStructureCellCount;
            LastDeltaConsumerStructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount = value.StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount;
            LastDeltaConsumerStructureBurnDamageRollbackZeroBurnableCapacityTargetCount = value.StructureBurnDamageRollbackZeroBurnableCapacityTargetCount;
            LastDeltaConsumerStructureBurnDamageRollbackMaterialValueLost = value.StructureBurnDamageRollbackMaterialValueLost;
            LastDeltaConsumerStructureBurnDamageRollbackClosedStructureCount = value.StructureBurnDamageRollbackClosedStructureCount;
            LastDeltaConsumerStructureBurnDamageRollbackRepairBlockedCount = value.StructureBurnDamageRollbackRepairBlockedCount;
            LastDeltaConsumerStructureBurnDamageRollbackRepairEligibleCount = value.StructureBurnDamageRollbackRepairEligibleCount;
            LastDeltaConsumerStructureBurnDamageRollbackScorchedStageCount = value.StructureBurnDamageRollbackScorchedStageCount;
            LastDeltaConsumerStructureBurnDamageRollbackPartialConstructionStageCount = value.StructureBurnDamageRollbackPartialConstructionStageCount;
            LastDeltaConsumerStructureBurnDamageRollbackUnfinishedStageCount = value.StructureBurnDamageRollbackUnfinishedStageCount;
            LastDeltaConsumerStructureBurnDamageRollbackVisualRollbackAppliedCount = value.StructureBurnDamageRollbackVisualRollbackAppliedCount;
            LastDeltaConsumerStructureBurnDamageRollbackConstructionPhaseEnteredCount = value.StructureBurnDamageRollbackConstructionPhaseEnteredCount;
            LastDeltaConsumerStructureBurnDamageRollbackTotalDamageApplied = value.StructureBurnDamageRollbackTotalDamageApplied;
            LastDeltaConsumerBurnDamageConsideredCellCount = value.BurnDamageConsideredCellCount;
            LastDeltaConsumerBurnDamageDamageCandidateCellCount = value.BurnDamageDamageCandidateCellCount;
            LastDeltaConsumerBurnDamageResolvedTargetCellCount = value.BurnDamageResolvedTargetCellCount;
            LastDeltaConsumerBurnDamageUnresolvedCellCount = value.BurnDamageUnresolvedCellCount;
            LastDeltaConsumerBurnDamageDuplicateCellSuppressedCount = value.BurnDamageDuplicateCellSuppressedCount;
            LastDeltaConsumerBurnDamageAppliedTargetCount = value.BurnDamageAppliedTargetCount;
            LastDeltaConsumerBurnDamageTotalDamageApplied = value.BurnDamageTotalDamageApplied;
            LastDeltaConsumerBurnDamagePersistenceWriteCount = value.BurnDamagePersistenceWriteCount;

            LastDeltaConsumerStoredGoodBurnConsideredDeltaCount = value.StoredGoodBurnConsideredDeltaCount;
            LastDeltaConsumerStoredGoodBurnMatchedStorageCellCount = value.StoredGoodBurnMatchedStorageCellCount;
            LastDeltaConsumerStoredGoodBurnDuplicateStorageTargetSuppressedCount = value.StoredGoodBurnDuplicateStorageTargetSuppressedCount;
            LastDeltaConsumerStoredGoodBurnableStackCount = value.StoredGoodBurnableStackCount;
            LastDeltaConsumerStoredGoodBurnDestroyedItemCount = value.StoredGoodBurnDestroyedItemCount;
            LastDeltaConsumerStoredGoodBurnHazardousGoodCount = value.StoredGoodBurnHazardousGoodCount;
            LastDeltaConsumerStoredGoodBurnUnknownResourceCount = value.StoredGoodBurnUnknownResourceCount;
            LastDeltaConsumerStoredGoodBurnSkippedNonBurnableItemCount = value.StoredGoodBurnSkippedNonBurnableItemCount;
            LastDeltaConsumerExplosiveInfrastructureConsideredDeltaCount = value.ExplosiveInfrastructureConsideredDeltaCount;
            LastDeltaConsumerExplosiveInfrastructureMatchedTargetCellCount = value.ExplosiveInfrastructureMatchedTargetCellCount;
            LastDeltaConsumerExplosiveInfrastructureDuplicateTargetSuppressedCount = value.ExplosiveInfrastructureDuplicateTargetSuppressedCount;
            LastDeltaConsumerExplosiveInfrastructureArmedTargetCount = value.ExplosiveInfrastructureArmedTargetCount;

            LastDeltaConsumerExplosiveInfrastructureTriggeredTargetCount = value.ExplosiveInfrastructureTriggeredTargetCount;
            LastDeltaConsumerExplosiveInfrastructureNativeTriggeredTargetCount = value.ExplosiveInfrastructureNativeTriggeredTargetCount;
            LastDeltaConsumerExplosiveInfrastructureHeatPulseCellCount = value.ExplosiveInfrastructureHeatPulseCellCount;
            LastDeltaConsumerExplosiveInfrastructureSkippedSettingDisabledCount = value.ExplosiveInfrastructureSkippedSettingDisabledCount;
            LastDeltaConsumerExplosiveInfrastructureSkippedAlreadyTriggeredCount = value.ExplosiveInfrastructureSkippedAlreadyTriggeredCount;
            LastDeltaConsumerExplosiveInfrastructureLastTriggeredDepth = value.ExplosiveInfrastructureLastTriggeredDepth;
            LastDeltaConsumerDetonatorFireSafetyConsideredDeltaCount = value.DetonatorFireSafetyConsideredDeltaCount;
            LastDeltaConsumerDetonatorFireSafetyMatchedTargetCellCount = value.DetonatorFireSafetyMatchedTargetCellCount;
            LastDeltaConsumerDetonatorFireSafetyDuplicateTargetSuppressedCount = value.DetonatorFireSafetyDuplicateTargetSuppressedCount;
            LastDeltaConsumerDetonatorFireSafetyDisabledTargetCount = value.DetonatorFireSafetyDisabledTargetCount;
            LastDeltaConsumerDetonatorFireSafetyArmedTargetCount = value.DetonatorFireSafetyArmedTargetCount;
            LastDeltaConsumerDetonatorFireSafetySkippedSettingDisabledCount = value.DetonatorFireSafetySkippedSettingDisabledCount;
            LastDeltaConsumerDetonatorFireSafetyRecoverabilityPreservedCount = value.DetonatorFireSafetyRecoverabilityPreservedCount;
            LastDeltaConsumerDetonatorFireSafetyRecoverabilityUnknownCount = value.DetonatorFireSafetyRecoverabilityUnknownCount;
            LastDeltaConsumerTunnelFireConsideredDeltaCount = value.TunnelFireConsideredDeltaCount;
            LastDeltaConsumerTunnelFireMatchedTargetCellCount = value.TunnelFireMatchedTargetCellCount;
            LastDeltaConsumerTunnelFireDuplicateTargetSuppressedCount = value.TunnelFireDuplicateTargetSuppressedCount;
            LastDeltaConsumerTunnelFireUnstableTargetCount = value.TunnelFireUnstableTargetCount;
            LastDeltaConsumerTunnelFireNativeExplodeAttemptedCount = value.TunnelFireNativeExplodeAttemptedCount;
            LastDeltaConsumerTunnelFireNativeExplodeAppliedCount = value.TunnelFireNativeExplodeAppliedCount;
            LastDeltaConsumerTunnelFireDestructionDeferredCount = value.TunnelFireDestructionDeferredCount;
            LastDeltaConsumerTunnelFireSkippedSettingDisabledCount = value.TunnelFireSkippedSettingDisabledCount;
            LastDeltaConsumerTunnelFireRecoverabilityPreservedCount = value.TunnelFireRecoverabilityPreservedCount;
            LastDeltaConsumerTunnelFireRecoverabilityUnknownCount = value.TunnelFireRecoverabilityUnknownCount;

            LastDeltaConsumerPathInfrastructureConsideredDeltaCount = value.PathInfrastructureConsideredDeltaCount;
            LastDeltaConsumerPathInfrastructureMatchedTargetCellCount = value.PathInfrastructureMatchedTargetCellCount;
            LastDeltaConsumerPathInfrastructureDuplicateTargetSuppressedCount = value.PathInfrastructureDuplicateTargetSuppressedCount;
            LastDeltaConsumerPathInfrastructureZeroCostTargetCount = value.PathInfrastructureZeroCostTargetCount;
            LastDeltaConsumerPathInfrastructureDamagedTargetCount = value.PathInfrastructureDamagedTargetCount;
            LastDeltaConsumerPathInfrastructureBlockedTargetCount = value.PathInfrastructureBlockedTargetCount;
            LastDeltaConsumerPathInfrastructureRepairEligibleTargetCount = value.PathInfrastructureRepairEligibleTargetCount;
            LastDeltaConsumerPathInfrastructureTotalDamageApplied = value.PathInfrastructureTotalDamageApplied;
            LastDeltaConsumerPowerInfrastructureConsideredDeltaCount = value.PowerInfrastructureConsideredDeltaCount;
            LastDeltaConsumerPowerInfrastructureMatchedTargetCellCount = value.PowerInfrastructureMatchedTargetCellCount;
            LastDeltaConsumerPowerInfrastructureDuplicateTargetSuppressedCount = value.PowerInfrastructureDuplicateTargetSuppressedCount;
            LastDeltaConsumerPowerInfrastructureMetalOnlyNoOpTargetCount = value.PowerInfrastructureMetalOnlyNoOpTargetCount;
            LastDeltaConsumerPowerInfrastructureDamagedTargetCount = value.PowerInfrastructureDamagedTargetCount;
            LastDeltaConsumerPowerInfrastructureDisabledOrDisconnectedTargetCount = value.PowerInfrastructureDisabledOrDisconnectedTargetCount;
            LastDeltaConsumerPowerInfrastructureRepairEligibleTargetCount = value.PowerInfrastructureRepairEligibleTargetCount;
            LastDeltaConsumerPowerInfrastructureTotalDamageApplied = value.PowerInfrastructureTotalDamageApplied;
            LastDeltaConsumerWaterInfrastructureConsideredDeltaCount = value.WaterInfrastructureConsideredDeltaCount;
            LastDeltaConsumerWaterInfrastructureMatchedTargetCellCount = value.WaterInfrastructureMatchedTargetCellCount;
            LastDeltaConsumerWaterInfrastructureDuplicateTargetSuppressedCount = value.WaterInfrastructureDuplicateTargetSuppressedCount;
            LastDeltaConsumerWaterInfrastructureInertMaterialNoOpTargetCount = value.WaterInfrastructureInertMaterialNoOpTargetCount;
            LastDeltaConsumerWaterInfrastructureDifficultToBurnNoOpTargetCount = value.WaterInfrastructureDifficultToBurnNoOpTargetCount;
            LastDeltaConsumerWaterInfrastructureBurnableMaterialValue = value.WaterInfrastructureBurnableMaterialValue;
            LastDeltaConsumerWaterInfrastructureDamagedTargetCount = value.WaterInfrastructureDamagedTargetCount;
            LastDeltaConsumerWaterInfrastructureWaterStateMutationAttemptCount = value.WaterInfrastructureWaterStateMutationAttemptCount;
            LastDeltaConsumerWaterInfrastructureRepairEligibleTargetCount = value.WaterInfrastructureRepairEligibleTargetCount;
            LastDeltaConsumerWaterInfrastructureTotalDamageApplied = value.WaterInfrastructureTotalDamageApplied;
            LastDeltaConsumerAlertCount = value.AlertCount;
        }
    }

    internal TimberbornBurnDamageRegistrationSummary Registration
    {
        init
        {
            BurnDamageRegisteredTargetCount = value.TargetCount;
            BurnDamageRegisteredOwnedCellCount = value.OwnedCellCount;
            BurnDamageRegisteredUnknownSpecCount = value.UnknownSpecCount;
            BurnDamageRegisteredMissingResourceCount = value.MissingResourceCount;
            BurnDamageRegisteredTotalCapacity = value.TotalDamageCapacity;
            BurnDamageRegisteredZeroCapacityTargetCount = value.ZeroCapacityTargetCount;
        }
    }

    internal PlantRegistrationSurvey.Counts Plants
    {
        init
        {
            BurnDamageRegisteredCropBurnTargetCount = value.Crops.TargetCount;
            BurnDamageRegisteredCropBurnOwnedCellCount = value.Crops.OwnedCellCount;
            BurnDamageRegisteredTreeBurnTargetCount = value.Trees.TargetCount;
            BurnDamageRegisteredTreeBurnOwnedCellCount = value.Trees.OwnedCellCount;
        }
    }

    internal TimberbornQaDeltaStimulusSustainedHeatState? SustainedHeat
    {
        init
        {
            QaDeltaStimulusTargetCellIndex = value?.CellIndex;
            QaDeltaStimulusTargetX = value?.X;
            QaDeltaStimulusTargetY = value?.Y;
            QaDeltaStimulusTargetZ = value?.Z;
            QaDeltaStimulusTargetSource = value?.TargetSource;
            QaDeltaStimulusSustainedHeatSetCell = value?.SetCell;
            QaDeltaStimulusSustainedHeatRequestedCycleCount = value?.RequestedCycleCount;
            QaDeltaStimulusSustainedHeatCompletedCycleCount = value?.CompletedCycleCount;
            QaDeltaStimulusSustainedHeatRemainingCycleCount = value?.RemainingCycleCount;
            QaDeltaStimulusSustainedHeatQueuedCycleNumber = value?.QueuedCycleNumber;
            QaDeltaStimulusSustainedHeatLastCompletedTick = value?.LastCompletedTick;
            QaDeltaStimulusSustainedHeatActive = value?.IsActive ?? false;
        }
    }

    internal TimberbornSelectedCropTargetDiagnostics SelectedCrop
    {
        init
        {
            SelectedCropTargetSelectionState = value.SelectionState;
            SelectedCropTargetObjectType = value.SelectedObjectType;
            SelectedCropTargetObjectName = value.SelectedObjectName;
            SelectedCropTargetBlockObjectName = value.BlockObjectName;
            SelectedCropTargetComponentCount = value.ComponentCount;
            SelectedCropTargetComponentTypes = value.ComponentTypes;
            SelectedCropTargetOccupiedCellCount = value.OccupiedCellCount;
            SelectedCropTargetOccupiedInGridCellCount = value.OccupiedInGridCellCount;
            SelectedCropTargetYieldDebug = value.YieldDebug;
            SelectedCropTargetFailureReason = value.FailureReason;
        }
    }

    internal TimberbornContaminationFireConsequenceSummary Contamination
    {
        init
        {
            ContaminationFireContaminatedAffectedMapCells = value.ContaminatedAffectedMapCellCount;
            ContaminationFireBadwaterWaterLikeMapCells = value.BadwaterWaterLikeMapCellCount;
            ContaminationFireContaminatedWaterLikeMapCells = value.ContaminatedWaterLikeMapCellCount;
            ContaminationFireBadwaterSuppressionInputs = value.BadwaterSuppressionInputCellCount;
            ContaminationFireContaminatedWaterSuppressionInputs = value.ContaminatedWaterSuppressionInputCellCount;
            ContaminationFireNativeDecontaminationAttempts = value.NativeDecontaminationAttemptCount;
        }
    }

    internal AshSnapshot Ash
    {
        init
        {
            AshFieldEntries = value.Entries;
            AshFieldFertileCells = value.Field.FertileAshCellCount;
            AshFieldSpentCells = value.Field.SpentAshCellCount;
            AshFieldTaintedCells = value.Field.TaintedAshCellCount;
            AshFieldContaminatedBurnSources = value.Field.ContaminatedBurnSourceCellCount;
            AshFieldContaminatedAffectedCells = value.Field.ContaminatedAffectedCellCount;
            AshFieldGrowthCandidateCells = value.Field.GrowthCandidateCellCount;
            AshFieldGrowthAppliedGrowables = value.Field.GrowthAppliedGrowableCount;
            AshFieldGrowthSkippedTaintedCells = value.Field.GrowthSkippedTaintedCellCount;
            AshFieldGrowthFailedApplications = value.Field.GrowthFailedConsequenceCount;
            ContaminationFireContaminatedBurnSources = value.Field.ContaminatedBurnSourceCellCount;
            ContaminationFireContaminatedAffectedCells = value.Field.ContaminatedAffectedCellCount;

            TaintedAshPoisonCandidateCells = value.Soil.CandidateCellCount;
            TaintedAshPoisonAppliedCells = value.Soil.AppliedCellCount;
            TaintedAshPoisonOutcome = value.Soil.Outcome.ToString().ToLowerInvariant();
            AshWaterWashoutCandidateAshCells = value.Washout.CandidateAshCellCount;
            AshWaterWashoutCleanAshWashed = value.Washout.CleanAshWashedCellCount;
            AshWaterWashoutTaintedAshWashed = value.Washout.TaintedAshWashedCellCount;
            AshWaterWashoutWaterTaintAttempts = value.Washout.WaterTaintAttemptCount;
            AshWaterWashoutWaterTaintSuccesses = value.Washout.WaterTaintSuccessCount;
            AshWaterWashoutNoOpCells = value.Washout.NoOpCellCount;

            FertileAshCollectedGoods = value.CollectedGoods;
            // The collection receipt measures units removed. It cannot explain depletion.
            FertileAshCollectionDepletedCells = null;
        }
    }

    internal GathererRange Gatherers
    {
        init
        {
            FertileAshGathererPosts = value.Flags;
            FertileAshCollectionCandidateCells = value.Deposits;
            FertileAshCollectionReachableCells = value.FlagsNearAsh;
            FertileAshCollectionSkippedTaintedOrSpentCells = value.SkippedTaintedOrSpent;
        }
    }

    internal TimberbornPlayerFireAlertCounters Alerts
    {
        init
        {
            LastPlayerFireAlertTick = value.LastAlertTick;
            LastPlayerFireAlertStartedFireCount = value.LastFireStartedCount;
            LastPlayerFireAlertFuelSpentCount = value.LastFuelSpentCount;
            LastPlayerFireAlertMaxHeat = value.LastMaxHeat;
            PlayerFireAlertNotificationCount = value.TotalNotificationCount;
            PlayerFireAlertPresentationFailureCount = value.PresentationFailureCount;
            PlayerFireAlertNotificationSent = value.LastNotificationSent;
            LastPlayerFireAlertMessage = value.LastMessage;

            WorldConsequenceFeedbackSourceEvents = value.TotalSourceEventCount;
            WorldConsequenceFeedbackCoalescedEvents = value.TotalCoalescedEventCount;
            WorldConsequenceFeedbackActiveFireEvents = value.ActiveFireEventCount;
            StructureOnFireEventsReceived = value.StructureOnFireEventCount;
            StructureOnFireEventsCoalesced = value.StructureOnFireCoalescedEventCount;
            StructureOnFireNotificationsSent = value.StructureOnFireNotificationCount;
            StructureOnFireNotificationsThrottled = value.StructureOnFireNotificationSuppressedThrottleCount;
            StructureOnFirePresentationFailures = value.StructureOnFirePresentationFailureCount;
            WorldConsequenceFeedbackStructureOnFireEvents = value.StructureOnFireEventCount;
            WorldConsequenceFeedbackBuildingDamageClosureEvents = value.BuildingDamageClosureEventCount;
            WorldConsequenceFeedbackPlantCropResourceLossEvents = value.PlantCropResourceLossEventCount;
            WorldConsequenceFeedbackBeaverDangerDeathEvents = value.BeaverDangerDeathEventCount;
            WorldConsequenceFeedbackAshAftermathEvents = value.AshAftermathEventCount;
            WorldConsequenceFeedbackNotifications = value.TotalNotificationCount;
            WorldConsequenceFeedbackActiveFireNotifications = value.ActiveFireNotificationCount;
            WorldConsequenceFeedbackStructureOnFireNotifications = value.StructureOnFireNotificationCount;
            WorldConsequenceFeedbackBuildingDamageClosureNotifications = value.BuildingDamageClosureNotificationCount;
            WorldConsequenceFeedbackPlantCropResourceLossNotifications = value.PlantCropResourceLossNotificationCount;
            WorldConsequenceFeedbackBeaverDangerDeathNotifications = value.BeaverDangerDeathNotificationCount;
            WorldConsequenceFeedbackAshAftermathNotifications = value.AshAftermathNotificationCount;
            WorldConsequenceFeedbackSuppressedThrottle = value.NotificationSuppressedThrottleCount;
            WorldConsequenceFeedbackPresentationFailures = value.PresentationFailureCount;
            WorldConsequenceFeedbackLogOnlyFallbacks = value.LogOnlyFallbackCount;
            WorldConsequenceFeedbackNotificationSent = value.LastNotificationSent;
            WorldConsequenceFeedbackNotificationSuppressed = value.LastNotificationSuppressed;
            WorldConsequenceFeedbackPrimaryClass = value.LastPrimaryClass.ToString().ToLowerInvariant();
        }
    }

    internal TimberbornGpuVisualFieldSurfaceState VisualSurface
    {
        init
        {
            VisualFieldSurfaceBound = value.IsBound;
            VisualFieldSurfaceCellCount = value.CellCount;
            VisualFieldSurfaceLastUpdatedTick = value.LastUpdatedTick;
        }
    }

    internal TimberbornSmokeHeightTelemetry SmokeHeight
    {
        init
        {
            SmokeHeightSmokeCellCount = value.SmokeCellCount;
            SmokeHeightGroundContactSmokeCellCount = value.GroundContactSmokeCellCount;
            SmokeHeightAbsoluteGroundSmokeCellCount = value.AbsoluteGroundSmokeCellCount;
            SmokeHeightNearBottomSmokeCellCount = value.NearBottomSmokeCellCount;
            SmokeHeightLowestSmokeZ = value.LowestSmokeZ;
            SmokeHeightHighestSmokeZ = value.HighestSmokeZ;
            SmokeHeightPeakSmoke = value.PeakSmoke;
            SmokeHeightSmokeCellCountAtLowestZ = value.SmokeCellCountAtLowestZ;
            SmokeHeightContaminatedSmokeCellCount = value.ContaminatedSmokeCellCount;
            SmokeHeightSourceSmokeCellCount = value.SourceSmokeCellCount;
            SmokeHeightNonSourceSmokeCellCount = value.NonSourceSmokeCellCount;
            SmokeHeightNonSourceGroundContactSmokeCellCount = value.NonSourceGroundContactSmokeCellCount;
            SmokeHeightMaxNonSourceSmokeDistanceFromSource = value.MaxNonSourceSmokeDistanceFromSource;
        }
    }

    internal TimberbornGpuFieldRendererCounters Renderer
    {
        init
        {
            GpuFieldRendererEnabled = value.RendererEnabled;
            GpuFieldRendererMaterialReady = value.MaterialReady;
            GpuFieldRendererSurfaceBound = value.VisualFieldSurfaceBound;
            GpuFieldRendererVisibleRegionCount = value.VisibleRegionCount;
            GpuFieldRendererUpdatedRegionCount = value.UpdatedRegionCount;
            GpuFieldRendererLastNonZeroUpdatedRegionCount = value.LastNonZeroUpdatedRegionCount;
            GpuFieldRendererLastNonZeroUpdatedRegionTick = value.LastNonZeroUpdatedRegionTick;
            GpuFieldRendererMaxUpdatedRegionCount = value.MaxUpdatedRegionCount;
            GpuFieldRendererDroppedRegionCount = value.DroppedRegionCount;
            GpuFieldRendererInvisibleRegionCount = value.InvisibleRegionCount;
            GpuFieldRendererMaterialFailureCount = value.MaterialFailureCount;
            GpuFieldRendererLastUpdatedTick = value.LastUpdatedTick;
        }
    }

    internal TimberbornBeaverFieldExposureSnapshot Exposure
    {
        init
        {
            ContaminationFireToxicSmokeCells = value.ToxicExposureCells;

            BeaverFieldExposureAvailable = value.IsAvailable;
            BeaverFieldExposureSampledBeavers = value.SampledBeavers;
            BeaverFieldExposureExposedBeavers = value.ExposedBeavers;
            BeaverFieldExposureRespiratoryCells = value.RespiratoryExposureCells;
            BeaverFieldExposureBurnCells = value.BurnExposureCells;
            BeaverFieldExposureContaminatedSmokeCells = value.ContaminatedSmokeCells;
            BeaverFieldExposureToxicCells = value.ToxicExposureCells;
            BeaverFieldExposureSteamCells = value.SteamCells;
            BeaverFieldExposureTaintedAftermathCells = value.TaintedAftermathCells;
            BeaverFieldExposureSkippedNoPositionApi = value.SkippedNoPositionApi;
            BeaverFieldExposureSkippedBoundedSampling = value.SkippedBoundedSampling;
            BeaverFieldExposureUnavailableReason = value.UnavailableReason;
        }
    }

    internal TimberbornBeaverFieldBehaviorCounters Behavior
    {
        init
        {
            BeaverFieldBehaviorDispatcherEnabled = value.DispatcherEnabled;
            BeaverFieldBehaviorTrackedBeavers = value.TrackedBeaverCount;
            BeaverFieldBehaviorDecisionsEvaluated = value.DecisionsEvaluated;
            BeaverFieldBehaviorSmokeDecisionsApplied = value.SmokeDecisionsApplied;
            BeaverFieldBehaviorToxicSmokeDecisionsApplied = value.ToxicSmokeDecisionsApplied;
            BeaverFieldBehaviorFireHeatDecisionsApplied = value.FireHeatDecisionsApplied;
            BeaverFieldBehaviorNoOpDecisionsApplied = value.NoOpDecisionsApplied;
            BeaverFieldBehaviorDecisionsSkippedCooldown = value.DecisionsSkippedCooldown;
            BeaverFieldBehaviorDecisionsSkippedBatch = value.DecisionsSkippedBatch;
            BeaverFieldBehaviorFailedDecisions = value.FailedDecisions;
            BeaverFieldBehaviorUnsupportedDecisions = value.UnsupportedDecisions;
            BeaverFieldBehaviorRecoveryActions = value.RecoveryActions;
            BeaverFieldBehaviorSmokeExposedSamples = value.SmokeExposedSamples;
            BeaverFieldBehaviorSmokeExposureAccumulatedSamples = value.SmokeExposureAccumulatedSamples;
            BeaverFieldBehaviorSmokeCoughingEntered = value.SmokeCoughingEntered;
            BeaverFieldBehaviorSmokeCoughingRecovered = value.SmokeCoughingRecovered;
            BeaverFieldBehaviorSmokeCoughingSlowdownsApplied = value.SmokeCoughingSlowdownsApplied;
            BeaverFieldBehaviorSmokeCoughingSlowdownsRecovered = value.SmokeCoughingSlowdownsRecovered;
            BeaverFieldBehaviorSmokeRecoveryDecays = value.SmokeRecoveryDecays;
            BeaverFieldBehaviorSmokeChokingSlowdownsApplied = value.SmokeChokingSlowdownsApplied;
            BeaverFieldBehaviorSmokeChokingSlowdownsRecovered = value.SmokeChokingSlowdownsRecovered;
            BeaverFieldBehaviorToxicSmokeExposedBeavers = value.ToxicSmokeExposedBeavers;
            BeaverFieldBehaviorToxicSmokeExposureAccumulatedSamples = value.ToxicSmokeExposureAccumulatedSamples;
            BeaverFieldBehaviorToxicSmokeRecoveryDecays = value.ToxicSmokeRecoveryDecays;
            BeaverFieldBehaviorFireHeatExposedBeavers = value.FireHeatExposedBeavers;
            BeaverFieldBehaviorFireHeatActiveFlameContacts = value.FireHeatActiveFlameContacts;
            BeaverFieldBehaviorFireHeatRecoveryDecays = value.FireHeatRecoveryDecays;
            BeaverFieldBehaviorPersistenceSaves = value.PersistenceSaveCount;
            BeaverFieldBehaviorPersistenceLoads = value.PersistenceLoadCount;
            BeaverFieldBehaviorLastDecisionTick = value.LastDecisionTick;
        }
    }

    internal TimberbornQaBurnDurationProofState BurnDuration
    {
        init
        {
            BurnDurationProofTarget = value.Target;
            BurnDurationProofTargetIndex = value.CellIndex;
            BurnDurationProofTargetX = value.X;
            BurnDurationProofTargetY = value.Y;
            BurnDurationProofTargetZ = value.Z;
            BurnDurationProofInitialFuel = value.InitialFuel;
            BurnDurationProofQueuedTick = value.QueuedTick;
            BurnDurationProofBurnStartTick = value.BurnStartTick;
            BurnDurationProofDepletionTick = value.DepletionTick;
            BurnDurationProofElapsedBurnTicks = value.ElapsedBurnTicks;
            BurnDurationProofTimeoutTicks = value.TimeoutTicks;
            BurnDurationProofSustainedHeatTicks = value.SustainedHeatTicks;
            BurnDurationProofSustainedHeatAppliedTicks = value.SustainedHeatAppliedTicks;
            BurnDurationProofSustainedHeatComplete = value.SustainedHeatComplete;
            BurnDurationProofTimedOut = value.TimedOut;
            BurnDurationProofStatus = value.Status;
        }
    }
}
