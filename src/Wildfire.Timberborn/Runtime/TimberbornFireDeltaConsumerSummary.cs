namespace Wildfire.Timberborn.Runtime;

// Keep the public counters and log keys stable for existing probes. Name the
// arguments below so that moving a counter cannot silently swap two readings.
public readonly record struct TimberbornFireDeltaConsumerSummary(
    uint Tick,
    int ChangedCellCount,
    int DebugVisualUpdatedCellCount,
    int DebugVisualCellCount,
    int StartedBurningCount,
    int StoppedBurningCount,
    int FuelDepletedCount,
    int HeatChangedCount,
    int WaterChangedCount,
    int VisualEffectEventCount,
    int VisualEffectFailureCount,
    int GameplayConsequenceCount,
    int BuildingBurnoutConsideredDeltaCount,
    int BuildingBurnoutMatchedCellCount,
    int BuildingBurnoutAppliedConsequenceCount,
    int StructureBurnDamageRollbackConsideredDeltaCount,
    int StructureBurnDamageRollbackMatchedStructureCellCount,
    int StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount,
    int StructureBurnDamageRollbackZeroBurnableCapacityTargetCount,
    int StructureBurnDamageRollbackMaterialValueLost,
    int StructureBurnDamageRollbackClosedStructureCount,
    int StructureBurnDamageRollbackRepairBlockedCount,
    int StructureBurnDamageRollbackRepairEligibleCount,
    int StructureBurnDamageRollbackScorchedStageCount,
    int StructureBurnDamageRollbackPartialConstructionStageCount,
    int StructureBurnDamageRollbackUnfinishedStageCount,
    int StructureBurnDamageRollbackVisualRollbackAppliedCount,
    int StructureBurnDamageRollbackConstructionPhaseEnteredCount,
    int StructureBurnDamageRollbackTotalDamageApplied,
    int BurnDamageConsideredCellCount,
    int BurnDamageDamageCandidateCellCount,
    int BurnDamageResolvedTargetCellCount,
    int BurnDamageUnresolvedCellCount,
    int BurnDamageDuplicateCellSuppressedCount,
    int BurnDamageAppliedTargetCount,
    int BurnDamageTotalDamageApplied,
    int BurnDamagePersistenceWriteCount,
    int CropBurnConsideredTargetCount,
    int CropBurnBurnableTargetCount,
    int CropBurnYieldLost,
    int CropBurnKilledCropCount,
    int CropBurnVisualStateUpdateCount,
    int CropBurnCoalescedCellCount,
    int CropBurnUnmappedTargetCount,
    int CropBurnUnknownHarvestResourceCount,
    int CropBurnNonBurnableTargetCount,
    int CropBurnFailedConsequenceCount,
    int TreeBurnConsideredTargetCount,
    int TreeBurnBurnableTargetCount,
    int TreeBurnYieldLost,
    int TreeBurnKilledTreeCount,
    int TreeBurnVisualStateUpdateCount,
    int TreeBurnCoalescedCellCount,
    int TreeBurnUnmappedTargetCount,
    int TreeBurnUnknownCuttableResourceCount,
    int TreeBurnNonBurnableTargetCount,
    int TreeBurnFailedConsequenceCount,
    int StoredGoodBurnConsideredDeltaCount,
    int StoredGoodBurnMatchedStorageCellCount,
    int StoredGoodBurnDuplicateStorageTargetSuppressedCount,
    int StoredGoodBurnableStackCount,
    int StoredGoodBurnDestroyedItemCount,
    int StoredGoodBurnHazardousGoodCount,
    int StoredGoodBurnUnknownResourceCount,
    int StoredGoodBurnSkippedNonBurnableItemCount,
    int ExplosiveInfrastructureConsideredDeltaCount,
    int ExplosiveInfrastructureMatchedTargetCellCount,
    int ExplosiveInfrastructureDuplicateTargetSuppressedCount,
    int ExplosiveInfrastructureArmedTargetCount,
    int ExplosiveInfrastructureTriggeredTargetCount,
    int ExplosiveInfrastructureNativeTriggeredTargetCount,
    int ExplosiveInfrastructureHeatPulseCellCount,
    int ExplosiveInfrastructureSkippedSettingDisabledCount,
    int ExplosiveInfrastructureSkippedAlreadyTriggeredCount,
    int ExplosiveInfrastructureLastTriggeredDepth,
    int DetonatorFireSafetyConsideredDeltaCount,
    int DetonatorFireSafetyMatchedTargetCellCount,
    int DetonatorFireSafetyDuplicateTargetSuppressedCount,
    int DetonatorFireSafetyDisabledTargetCount,
    int DetonatorFireSafetyArmedTargetCount,
    int DetonatorFireSafetySkippedSettingDisabledCount,
    int DetonatorFireSafetyRecoverabilityPreservedCount,
    int DetonatorFireSafetyRecoverabilityUnknownCount,
    int TunnelFireConsideredDeltaCount,
    int TunnelFireMatchedTargetCellCount,
    int TunnelFireDuplicateTargetSuppressedCount,
    int TunnelFireUnstableTargetCount,
    int TunnelFireNativeExplodeAttemptedCount,
    int TunnelFireNativeExplodeAppliedCount,
    int TunnelFireDestructionDeferredCount,
    int TunnelFireSkippedSettingDisabledCount,
    int TunnelFireRecoverabilityPreservedCount,
    int TunnelFireRecoverabilityUnknownCount,
    int PathInfrastructureConsideredDeltaCount,
    int PathInfrastructureMatchedTargetCellCount,
    int PathInfrastructureDuplicateTargetSuppressedCount,
    int PathInfrastructureZeroCostTargetCount,
    int PathInfrastructureDamagedTargetCount,
    int PathInfrastructureBlockedTargetCount,
    int PathInfrastructureRepairEligibleTargetCount,
    int PathInfrastructureTotalDamageApplied,
    int PowerInfrastructureConsideredDeltaCount,
    int PowerInfrastructureMatchedTargetCellCount,
    int PowerInfrastructureDuplicateTargetSuppressedCount,
    int PowerInfrastructureMetalOnlyNoOpTargetCount,
    int PowerInfrastructureDamagedTargetCount,
    int PowerInfrastructureDisabledOrDisconnectedTargetCount,
    int PowerInfrastructureRepairEligibleTargetCount,
    int PowerInfrastructureTotalDamageApplied,
    int WaterInfrastructureConsideredDeltaCount,
    int WaterInfrastructureMatchedTargetCellCount,
    int WaterInfrastructureDuplicateTargetSuppressedCount,
    int WaterInfrastructureInertMaterialNoOpTargetCount,
    int WaterInfrastructureDifficultToBurnNoOpTargetCount,
    int WaterInfrastructureBurnableMaterialValue,
    int WaterInfrastructureDamagedTargetCount,
    int WaterInfrastructureWaterStateMutationAttemptCount,
    int WaterInfrastructureRepairEligibleTargetCount,
    int WaterInfrastructureTotalDamageApplied,
    int AshFieldSourceEventCount,
    int AshFieldContaminatedBurnSourceCellCount,
    int AshFieldContaminatedAffectedCellCount,
    int AshFieldNewAshCellCount,
    int AshFieldFertileAshCellCount,
    int AshFieldSpentAshCellCount,
    int AshFieldTaintedAshCellCount,
    int AshFieldDecayedAshCellCount,
    int AshFieldGrowthCandidateCellCount,
    int AshFieldGrowthAppliedGrowableCount,
    int AshFieldGrowthSkippedTaintedCellCount,
    int AshFieldGrowthFailedConsequenceCount,
    int AshFieldGrowthUnsupportedGrowableCount,
    int AshFieldPersistenceSaveCount,
    int AshFieldPersistenceLoadCount,
    int AlertCount,
    int MaxHeat)
{
    public static readonly TimberbornFireDeltaConsumerSummary Empty = default;

    public static TimberbornFireDeltaConsumerSummary FromDecisions(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions,
        int debugVisualUpdatedCellCount,
        int debugVisualCellCount,
        int visualEffectEventCount,
        int visualEffectFailureCount,
        int gameplayConsequenceCount,
        TimberbornBuildingBurnoutConsequenceSummary buildingBurnoutSummary,
        TimberbornStructureBurnDamageRollbackSummary structureBurnDamageRollbackSummary,
        TimberbornBurnDamageApplySummary burnDamageSummary,
        TimberbornCropBurnConsequenceSummary cropBurnSummary,
        TimberbornTreeBurnConsequenceSummary treeBurnSummary,
        TimberbornStoredGoodBurnConsequenceSummary storedGoodBurnSummary,
        TimberbornExplosiveInfrastructureConsequenceSummary explosiveInfrastructureSummary,
        TimberbornDetonatorFireSafetySummary detonatorFireSafetySummary,
        TimberbornTunnelFireSummary tunnelFireSummary,
        TimberbornPathInfrastructureFireSummary pathInfrastructureSummary,
        TimberbornPowerInfrastructureFireSummary powerInfrastructureSummary,
        TimberbornWaterInfrastructureFireSummary waterInfrastructureSummary,
        TimberbornAshFieldSummary ashFieldSummary,
        int alertCount)
    {
        int started = 0, stopped = 0, depleted = 0, heatChanged = 0, waterChanged = 0;
        int maxHeat = decisions.Count == 0 ? 0 : int.MinValue;
        for (int i = 0; i < decisions.Count; i++)
        {
            var decision = decisions[i];
            if (decision.StartedBurning) started++;
            if (decision.StoppedBurning) stopped++;
            if (decision.FuelDepleted) depleted++;
            if (decision.HeatChanged) heatChanged++;
            if (decision.WaterChanged) waterChanged++;
            maxHeat = Math.Max(maxHeat, decision.NewHeat);
        }

        return new TimberbornFireDeltaConsumerSummary(
            Tick: tick,
            ChangedCellCount: decisions.Count,
            DebugVisualUpdatedCellCount: debugVisualUpdatedCellCount,
            DebugVisualCellCount: debugVisualCellCount,
            StartedBurningCount: started,
            StoppedBurningCount: stopped,
            FuelDepletedCount: depleted,
            HeatChangedCount: heatChanged,
            WaterChangedCount: waterChanged,
            VisualEffectEventCount: visualEffectEventCount,
            VisualEffectFailureCount: visualEffectFailureCount,
            GameplayConsequenceCount: gameplayConsequenceCount,

            BuildingBurnoutConsideredDeltaCount: buildingBurnoutSummary.ConsideredDeltaCount,
            BuildingBurnoutMatchedCellCount: buildingBurnoutSummary.MatchedBuildingCellCount,
            BuildingBurnoutAppliedConsequenceCount: buildingBurnoutSummary.AppliedConsequenceCount,

            StructureBurnDamageRollbackConsideredDeltaCount: structureBurnDamageRollbackSummary.ConsideredDeltaCount,
            StructureBurnDamageRollbackMatchedStructureCellCount:
                structureBurnDamageRollbackSummary.MatchedStructureCellCount,
            StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount:
                structureBurnDamageRollbackSummary.DuplicateStructureTargetSuppressedCount,
            StructureBurnDamageRollbackZeroBurnableCapacityTargetCount:
                structureBurnDamageRollbackSummary.ZeroBurnableCapacityTargetCount,
            StructureBurnDamageRollbackMaterialValueLost: structureBurnDamageRollbackSummary.MaterialValueLost,
            StructureBurnDamageRollbackClosedStructureCount: structureBurnDamageRollbackSummary.ClosedStructureCount,
            StructureBurnDamageRollbackRepairBlockedCount: structureBurnDamageRollbackSummary.RepairBlockedCount,
            StructureBurnDamageRollbackRepairEligibleCount: structureBurnDamageRollbackSummary.RepairEligibleCount,
            StructureBurnDamageRollbackScorchedStageCount: structureBurnDamageRollbackSummary.ScorchedStageCount,
            StructureBurnDamageRollbackPartialConstructionStageCount:
                structureBurnDamageRollbackSummary.PartialConstructionStageCount,
            StructureBurnDamageRollbackUnfinishedStageCount: structureBurnDamageRollbackSummary.UnfinishedStageCount,
            StructureBurnDamageRollbackVisualRollbackAppliedCount:
                structureBurnDamageRollbackSummary.VisualRollbackAppliedCount,
            StructureBurnDamageRollbackConstructionPhaseEnteredCount:
                structureBurnDamageRollbackSummary.ConstructionPhaseEnteredCount,
            StructureBurnDamageRollbackTotalDamageApplied: structureBurnDamageRollbackSummary.TotalDamageApplied,

            BurnDamageConsideredCellCount: burnDamageSummary.ConsideredCellCount,
            BurnDamageDamageCandidateCellCount: burnDamageSummary.DamageCandidateCellCount,
            BurnDamageResolvedTargetCellCount: burnDamageSummary.ResolvedTargetCellCount,
            BurnDamageUnresolvedCellCount: burnDamageSummary.UnresolvedCellCount,
            BurnDamageDuplicateCellSuppressedCount: burnDamageSummary.DuplicateCellSuppressedCount,
            BurnDamageAppliedTargetCount: burnDamageSummary.DamageAppliedTargetCount,
            BurnDamageTotalDamageApplied: burnDamageSummary.TotalDamageApplied,
            BurnDamagePersistenceWriteCount: burnDamageSummary.PersistenceWriteCount,

            CropBurnConsideredTargetCount: cropBurnSummary.ConsideredCropTargetCount,
            CropBurnBurnableTargetCount: cropBurnSummary.BurnableCropTargetCount,
            CropBurnYieldLost: cropBurnSummary.YieldLost,
            CropBurnKilledCropCount: cropBurnSummary.KilledCropCount,
            CropBurnVisualStateUpdateCount: cropBurnSummary.VisualStateUpdateCount,
            CropBurnCoalescedCellCount: cropBurnSummary.CoalescedCellCount,
            CropBurnUnmappedTargetCount: cropBurnSummary.UnmappedTargetCount,
            CropBurnUnknownHarvestResourceCount: cropBurnSummary.UnknownHarvestResourceCount,
            CropBurnNonBurnableTargetCount: cropBurnSummary.NonBurnableCropTargetCount,
            CropBurnFailedConsequenceCount: cropBurnSummary.FailedConsequenceCount,

            TreeBurnConsideredTargetCount: treeBurnSummary.ConsideredTreeTargetCount,
            TreeBurnBurnableTargetCount: treeBurnSummary.BurnableTreeTargetCount,
            TreeBurnYieldLost: treeBurnSummary.YieldLost,
            TreeBurnKilledTreeCount: treeBurnSummary.KilledTreeCount,
            TreeBurnVisualStateUpdateCount: treeBurnSummary.VisualStateUpdateCount,
            TreeBurnCoalescedCellCount: treeBurnSummary.CoalescedCellCount,
            TreeBurnUnmappedTargetCount: treeBurnSummary.UnmappedTargetCount,
            TreeBurnUnknownCuttableResourceCount: treeBurnSummary.UnknownCuttableResourceCount,
            TreeBurnNonBurnableTargetCount: treeBurnSummary.NonBurnableTreeTargetCount,
            TreeBurnFailedConsequenceCount: treeBurnSummary.FailedConsequenceCount,

            StoredGoodBurnConsideredDeltaCount: storedGoodBurnSummary.ConsideredDeltaCount,
            StoredGoodBurnMatchedStorageCellCount: storedGoodBurnSummary.MatchedStorageCellCount,
            StoredGoodBurnDuplicateStorageTargetSuppressedCount:
                storedGoodBurnSummary.DuplicateStorageTargetSuppressedCount,
            StoredGoodBurnableStackCount: storedGoodBurnSummary.BurnableStackCount,
            StoredGoodBurnDestroyedItemCount: storedGoodBurnSummary.DestroyedItemCount,
            StoredGoodBurnHazardousGoodCount: storedGoodBurnSummary.HazardousGoodCount,
            StoredGoodBurnUnknownResourceCount: storedGoodBurnSummary.UnknownResourceCount,
            StoredGoodBurnSkippedNonBurnableItemCount: storedGoodBurnSummary.SkippedNonBurnableItemCount,

            ExplosiveInfrastructureConsideredDeltaCount: explosiveInfrastructureSummary.ConsideredDeltaCount,
            ExplosiveInfrastructureMatchedTargetCellCount: explosiveInfrastructureSummary.MatchedTargetCellCount,
            ExplosiveInfrastructureDuplicateTargetSuppressedCount:
                explosiveInfrastructureSummary.DuplicateTargetSuppressedCount,
            ExplosiveInfrastructureArmedTargetCount: explosiveInfrastructureSummary.ArmedTargetCount,
            ExplosiveInfrastructureTriggeredTargetCount: explosiveInfrastructureSummary.TriggeredTargetCount,
            ExplosiveInfrastructureNativeTriggeredTargetCount:
                explosiveInfrastructureSummary.NativeTriggeredTargetCount,
            ExplosiveInfrastructureHeatPulseCellCount: explosiveInfrastructureSummary.HeatPulseCellCount,
            ExplosiveInfrastructureSkippedSettingDisabledCount:
                explosiveInfrastructureSummary.SkippedSettingDisabledCount,
            ExplosiveInfrastructureSkippedAlreadyTriggeredCount:
                explosiveInfrastructureSummary.SkippedAlreadyTriggeredCount,
            ExplosiveInfrastructureLastTriggeredDepth: explosiveInfrastructureSummary.LastTriggeredDepth,

            DetonatorFireSafetyConsideredDeltaCount: detonatorFireSafetySummary.ConsideredDeltaCount,
            DetonatorFireSafetyMatchedTargetCellCount: detonatorFireSafetySummary.MatchedTargetCellCount,
            DetonatorFireSafetyDuplicateTargetSuppressedCount:
                detonatorFireSafetySummary.DuplicateTargetSuppressedCount,
            DetonatorFireSafetyDisabledTargetCount: detonatorFireSafetySummary.DisabledTargetCount,
            DetonatorFireSafetyArmedTargetCount: detonatorFireSafetySummary.ArmedTargetCount,
            DetonatorFireSafetySkippedSettingDisabledCount: detonatorFireSafetySummary.SkippedSettingDisabledCount,
            DetonatorFireSafetyRecoverabilityPreservedCount: detonatorFireSafetySummary.RecoverabilityPreservedCount,
            DetonatorFireSafetyRecoverabilityUnknownCount: detonatorFireSafetySummary.RecoverabilityUnknownCount,

            TunnelFireConsideredDeltaCount: tunnelFireSummary.ConsideredDeltaCount,
            TunnelFireMatchedTargetCellCount: tunnelFireSummary.MatchedTargetCellCount,
            TunnelFireDuplicateTargetSuppressedCount: tunnelFireSummary.DuplicateTargetSuppressedCount,
            TunnelFireUnstableTargetCount: tunnelFireSummary.UnstableTargetCount,
            TunnelFireNativeExplodeAttemptedCount: tunnelFireSummary.NativeExplodeAttemptedCount,
            TunnelFireNativeExplodeAppliedCount: tunnelFireSummary.NativeExplodeAppliedCount,
            TunnelFireDestructionDeferredCount: tunnelFireSummary.DestructionDeferredCount,
            TunnelFireSkippedSettingDisabledCount: tunnelFireSummary.SkippedSettingDisabledCount,
            TunnelFireRecoverabilityPreservedCount: tunnelFireSummary.RecoverabilityPreservedCount,
            TunnelFireRecoverabilityUnknownCount: tunnelFireSummary.RecoverabilityUnknownCount,

            PathInfrastructureConsideredDeltaCount: pathInfrastructureSummary.ConsideredDeltaCount,
            PathInfrastructureMatchedTargetCellCount: pathInfrastructureSummary.MatchedTargetCellCount,
            PathInfrastructureDuplicateTargetSuppressedCount: pathInfrastructureSummary.DuplicateTargetSuppressedCount,
            PathInfrastructureZeroCostTargetCount: pathInfrastructureSummary.ZeroCostPathTargetCount,
            PathInfrastructureDamagedTargetCount: pathInfrastructureSummary.DamagedTargetCount,
            PathInfrastructureBlockedTargetCount: pathInfrastructureSummary.BlockedTargetCount,
            PathInfrastructureRepairEligibleTargetCount: pathInfrastructureSummary.RepairEligibleTargetCount,
            PathInfrastructureTotalDamageApplied: pathInfrastructureSummary.TotalDamageApplied,

            PowerInfrastructureConsideredDeltaCount: powerInfrastructureSummary.ConsideredDeltaCount,
            PowerInfrastructureMatchedTargetCellCount: powerInfrastructureSummary.MatchedTargetCellCount,
            PowerInfrastructureDuplicateTargetSuppressedCount:
                powerInfrastructureSummary.DuplicateTargetSuppressedCount,
            PowerInfrastructureMetalOnlyNoOpTargetCount: powerInfrastructureSummary.MetalOnlyNoOpTargetCount,
            PowerInfrastructureDamagedTargetCount: powerInfrastructureSummary.DamagedTargetCount,
            PowerInfrastructureDisabledOrDisconnectedTargetCount:
                powerInfrastructureSummary.DisabledOrDisconnectedTargetCount,
            PowerInfrastructureRepairEligibleTargetCount: powerInfrastructureSummary.RepairEligibleTargetCount,
            PowerInfrastructureTotalDamageApplied: powerInfrastructureSummary.TotalDamageApplied,

            WaterInfrastructureConsideredDeltaCount: waterInfrastructureSummary.ConsideredDeltaCount,
            WaterInfrastructureMatchedTargetCellCount: waterInfrastructureSummary.MatchedTargetCellCount,
            WaterInfrastructureDuplicateTargetSuppressedCount:
                waterInfrastructureSummary.DuplicateTargetSuppressedCount,
            WaterInfrastructureInertMaterialNoOpTargetCount: waterInfrastructureSummary.InertMaterialNoOpTargetCount,
            WaterInfrastructureDifficultToBurnNoOpTargetCount:
                waterInfrastructureSummary.DifficultToBurnNoOpTargetCount,
            WaterInfrastructureBurnableMaterialValue: waterInfrastructureSummary.BurnableMaterialValue,
            WaterInfrastructureDamagedTargetCount: waterInfrastructureSummary.DamagedTargetCount,
            WaterInfrastructureWaterStateMutationAttemptCount:
                waterInfrastructureSummary.WaterStateMutationAttemptCount,
            WaterInfrastructureRepairEligibleTargetCount: waterInfrastructureSummary.RepairEligibleTargetCount,
            WaterInfrastructureTotalDamageApplied: waterInfrastructureSummary.TotalDamageApplied,

            AshFieldSourceEventCount: ashFieldSummary.SourceEventCount,
            AshFieldContaminatedBurnSourceCellCount: ashFieldSummary.ContaminatedBurnSourceCellCount,
            AshFieldContaminatedAffectedCellCount: ashFieldSummary.ContaminatedAffectedCellCount,
            AshFieldNewAshCellCount: ashFieldSummary.NewAshCellCount,
            AshFieldFertileAshCellCount: ashFieldSummary.FertileAshCellCount,
            AshFieldSpentAshCellCount: ashFieldSummary.SpentAshCellCount,
            AshFieldTaintedAshCellCount: ashFieldSummary.TaintedAshCellCount,
            AshFieldDecayedAshCellCount: ashFieldSummary.DecayedAshCellCount,
            AshFieldGrowthCandidateCellCount: ashFieldSummary.GrowthCandidateCellCount,
            AshFieldGrowthAppliedGrowableCount: ashFieldSummary.GrowthAppliedGrowableCount,
            AshFieldGrowthSkippedTaintedCellCount: ashFieldSummary.GrowthSkippedTaintedCellCount,
            AshFieldGrowthFailedConsequenceCount: ashFieldSummary.GrowthFailedConsequenceCount,
            AshFieldGrowthUnsupportedGrowableCount: ashFieldSummary.GrowthUnsupportedGrowableCount,
            AshFieldPersistenceSaveCount: ashFieldSummary.PersistenceSaveCount,
            AshFieldPersistenceLoadCount: ashFieldSummary.PersistenceLoadCount,

            AlertCount: alertCount,
            MaxHeat: maxHeat);
    }

    public string ToLogToken()
    {
        return "wildfire_timberborn_delta_consumer_completed " +
            $"tick={Tick} " +
            $"changed_cells={ChangedCellCount} " +
            $"debug_visual_updated_cells={DebugVisualUpdatedCellCount} " +
            $"debug_visual_cells={DebugVisualCellCount} " +
            $"started_burning={StartedBurningCount} " +
            $"stopped_burning={StoppedBurningCount} " +
            $"fuel_depleted={FuelDepletedCount} " +
            $"heat_changed={HeatChangedCount} " +
            $"water_changed={WaterChangedCount} " +
            $"visual_effect_events={VisualEffectEventCount} " +
            $"visual_effect_failures={VisualEffectFailureCount} " +
            $"gameplay_consequences={GameplayConsequenceCount} " +
            $"building_burnout_considered_deltas={BuildingBurnoutConsideredDeltaCount} " +
            $"building_burnout_matched_cells={BuildingBurnoutMatchedCellCount} " +
            $"building_burnout_applied_consequences={BuildingBurnoutAppliedConsequenceCount} " +
            $"structure_burn_damage_rollback_considered_deltas={StructureBurnDamageRollbackConsideredDeltaCount} " +
            $"structure_burn_damage_rollback_matched_structure_cells={StructureBurnDamageRollbackMatchedStructureCellCount} " +
            $"structure_burn_damage_rollback_duplicate_structure_targets_suppressed={StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount} " +
            $"structure_burn_damage_rollback_zero_burnable_capacity_targets={StructureBurnDamageRollbackZeroBurnableCapacityTargetCount} " +
            $"structure_burn_damage_rollback_material_value_lost={StructureBurnDamageRollbackMaterialValueLost} " +
            $"structure_burn_damage_rollback_closed_structures={StructureBurnDamageRollbackClosedStructureCount} " +
            $"structure_burn_damage_rollback_repair_blocked={StructureBurnDamageRollbackRepairBlockedCount} " +
            $"structure_burn_damage_rollback_repair_eligible={StructureBurnDamageRollbackRepairEligibleCount} " +
            $"structure_burn_damage_rollback_stage_scorched={StructureBurnDamageRollbackScorchedStageCount} " +
            $"structure_burn_damage_rollback_stage_partial_construction={StructureBurnDamageRollbackPartialConstructionStageCount} " +
            $"structure_burn_damage_rollback_stage_unfinished={StructureBurnDamageRollbackUnfinishedStageCount} " +
            $"structure_burn_damage_rollback_visual_applied={StructureBurnDamageRollbackVisualRollbackAppliedCount} " +
            $"structure_burn_damage_rollback_construction_phase_entered={StructureBurnDamageRollbackConstructionPhaseEnteredCount} " +
            $"structure_burn_damage_rollback_total_damage_applied={StructureBurnDamageRollbackTotalDamageApplied} " +
            $"burn_damage_considered_cells={BurnDamageConsideredCellCount} " +
            $"burn_damage_candidate_cells={BurnDamageDamageCandidateCellCount} " +
            $"burn_damage_resolved_target_cells={BurnDamageResolvedTargetCellCount} " +
            $"burn_damage_unresolved_cells={BurnDamageUnresolvedCellCount} " +
            $"burn_damage_duplicate_cells_suppressed={BurnDamageDuplicateCellSuppressedCount} " +
            $"burn_damage_applied_targets={BurnDamageAppliedTargetCount} " +
            $"burn_damage_total_damage_applied={BurnDamageTotalDamageApplied} " +
            $"burn_damage_persistence_writes={BurnDamagePersistenceWriteCount} " +
            $"crop_burn_considered_targets={CropBurnConsideredTargetCount} " +
            $"crop_burn_burnable_targets={CropBurnBurnableTargetCount} " +
            $"crop_burn_yield_lost={CropBurnYieldLost} " +
            $"crop_burn_killed_crops={CropBurnKilledCropCount} " +
            $"crop_burn_visual_state_updates={CropBurnVisualStateUpdateCount} " +
            $"crop_burn_coalesced_cells={CropBurnCoalescedCellCount} " +
            $"crop_burn_unmapped_targets={CropBurnUnmappedTargetCount} " +
            $"crop_burn_unknown_harvest_resources={CropBurnUnknownHarvestResourceCount} " +
            $"crop_burn_non_burnable_targets={CropBurnNonBurnableTargetCount} " +
            $"tree_burn_considered_targets={TreeBurnConsideredTargetCount} " +
            $"tree_burn_burnable_targets={TreeBurnBurnableTargetCount} " +
            $"tree_burn_yield_lost={TreeBurnYieldLost} " +
            $"tree_burn_killed_trees={TreeBurnKilledTreeCount} " +
            $"tree_burn_visual_state_updates={TreeBurnVisualStateUpdateCount} " +
            $"tree_burn_coalesced_cells={TreeBurnCoalescedCellCount} " +
            $"tree_burn_unmapped_targets={TreeBurnUnmappedTargetCount} " +
            $"tree_burn_unknown_cuttable_resources={TreeBurnUnknownCuttableResourceCount} " +
            $"tree_burn_non_burnable_targets={TreeBurnNonBurnableTargetCount} " +
            $"stored_good_burn_considered_deltas={StoredGoodBurnConsideredDeltaCount} " +
            $"stored_good_burn_matched_storage_cells={StoredGoodBurnMatchedStorageCellCount} " +
            $"stored_good_burn_duplicate_storage_targets_suppressed={StoredGoodBurnDuplicateStorageTargetSuppressedCount} " +
            $"stored_good_burnable_stacks={StoredGoodBurnableStackCount} " +
            $"stored_good_burn_destroyed_items={StoredGoodBurnDestroyedItemCount} " +
            $"stored_good_burn_hazardous_goods={StoredGoodBurnHazardousGoodCount} " +
            $"stored_good_burn_unknown_resources={StoredGoodBurnUnknownResourceCount} " +
            $"stored_good_burn_skipped_non_burnable_items={StoredGoodBurnSkippedNonBurnableItemCount} " +
            $"explosive_infrastructure_considered_deltas={ExplosiveInfrastructureConsideredDeltaCount} " +
            $"explosive_infrastructure_matched_target_cells={ExplosiveInfrastructureMatchedTargetCellCount} " +
            $"explosive_infrastructure_duplicate_targets_suppressed={ExplosiveInfrastructureDuplicateTargetSuppressedCount} " +
            $"explosive_infrastructure_armed_targets={ExplosiveInfrastructureArmedTargetCount} " +
            $"explosive_infrastructure_triggered_targets={ExplosiveInfrastructureTriggeredTargetCount} " +
            $"explosive_infrastructure_native_triggered_targets={ExplosiveInfrastructureNativeTriggeredTargetCount} " +
            $"explosive_infrastructure_heat_pulse_cells={ExplosiveInfrastructureHeatPulseCellCount} " +
            $"explosive_infrastructure_skipped_setting_disabled={ExplosiveInfrastructureSkippedSettingDisabledCount} " +
            $"explosive_infrastructure_skipped_already_triggered={ExplosiveInfrastructureSkippedAlreadyTriggeredCount} " +
            $"explosive_infrastructure_last_triggered_depth={ExplosiveInfrastructureLastTriggeredDepth} " +
            $"detonator_fire_safety_considered_deltas={DetonatorFireSafetyConsideredDeltaCount} " +
            $"detonator_fire_safety_matched_target_cells={DetonatorFireSafetyMatchedTargetCellCount} " +
            $"detonator_fire_safety_duplicate_targets_suppressed={DetonatorFireSafetyDuplicateTargetSuppressedCount} " +
            $"detonator_fire_safety_disabled_targets={DetonatorFireSafetyDisabledTargetCount} " +
            $"detonator_fire_safety_armed_targets={DetonatorFireSafetyArmedTargetCount} " +
            $"detonator_fire_safety_skipped_setting_disabled={DetonatorFireSafetySkippedSettingDisabledCount} " +
            $"detonator_fire_safety_recoverability_preserved={DetonatorFireSafetyRecoverabilityPreservedCount} " +
            $"detonator_fire_safety_recoverability_unknown={DetonatorFireSafetyRecoverabilityUnknownCount} " +
            $"tunnel_fire_considered_deltas={TunnelFireConsideredDeltaCount} " +
            $"tunnel_fire_matched_target_cells={TunnelFireMatchedTargetCellCount} " +
            $"tunnel_fire_duplicate_targets_suppressed={TunnelFireDuplicateTargetSuppressedCount} " +
            $"tunnel_fire_unstable_targets={TunnelFireUnstableTargetCount} " +
            $"tunnel_fire_native_explode_attempted={TunnelFireNativeExplodeAttemptedCount} " +
            $"tunnel_fire_native_explode_applied={TunnelFireNativeExplodeAppliedCount} " +
            $"tunnel_fire_destruction_deferred={TunnelFireDestructionDeferredCount} " +
            $"tunnel_fire_skipped_setting_disabled={TunnelFireSkippedSettingDisabledCount} " +
            $"tunnel_fire_recoverability_preserved={TunnelFireRecoverabilityPreservedCount} " +
            $"tunnel_fire_recoverability_unknown={TunnelFireRecoverabilityUnknownCount} " +
            $"path_infrastructure_considered_deltas={PathInfrastructureConsideredDeltaCount} " +
            $"path_infrastructure_matched_target_cells={PathInfrastructureMatchedTargetCellCount} " +
            $"path_infrastructure_duplicate_targets_suppressed={PathInfrastructureDuplicateTargetSuppressedCount} " +
            $"path_infrastructure_zero_cost_targets={PathInfrastructureZeroCostTargetCount} " +
            $"path_infrastructure_damaged_targets={PathInfrastructureDamagedTargetCount} " +
            $"path_infrastructure_blocked_targets={PathInfrastructureBlockedTargetCount} " +
            $"path_infrastructure_repair_eligible_targets={PathInfrastructureRepairEligibleTargetCount} " +
            $"path_infrastructure_total_damage_applied={PathInfrastructureTotalDamageApplied} " +
            $"power_infrastructure_considered_deltas={PowerInfrastructureConsideredDeltaCount} " +
            $"power_infrastructure_matched_target_cells={PowerInfrastructureMatchedTargetCellCount} " +
            $"power_infrastructure_duplicate_targets_suppressed={PowerInfrastructureDuplicateTargetSuppressedCount} " +
            $"power_infrastructure_metal_only_noop_targets={PowerInfrastructureMetalOnlyNoOpTargetCount} " +
            $"power_infrastructure_damaged_targets={PowerInfrastructureDamagedTargetCount} " +
            $"power_infrastructure_disabled_or_disconnected_targets={PowerInfrastructureDisabledOrDisconnectedTargetCount} " +
            $"power_infrastructure_repair_eligible_targets={PowerInfrastructureRepairEligibleTargetCount} " +
            $"power_infrastructure_total_damage_applied={PowerInfrastructureTotalDamageApplied} " +
            $"water_infrastructure_considered_deltas={WaterInfrastructureConsideredDeltaCount} " +
            $"water_infrastructure_matched_target_cells={WaterInfrastructureMatchedTargetCellCount} " +
            $"water_infrastructure_duplicate_targets_suppressed={WaterInfrastructureDuplicateTargetSuppressedCount} " +
            $"water_infrastructure_inert_material_noop_targets={WaterInfrastructureInertMaterialNoOpTargetCount} " +
            $"water_infrastructure_difficult_to_burn_noop_targets={WaterInfrastructureDifficultToBurnNoOpTargetCount} " +
            $"water_infrastructure_burnable_material_value={WaterInfrastructureBurnableMaterialValue} " +
            $"water_infrastructure_damaged_targets={WaterInfrastructureDamagedTargetCount} " +
            $"water_infrastructure_water_state_mutation_attempts={WaterInfrastructureWaterStateMutationAttemptCount} " +
            $"water_infrastructure_repair_eligible_targets={WaterInfrastructureRepairEligibleTargetCount} " +
            $"water_infrastructure_total_damage_applied={WaterInfrastructureTotalDamageApplied} " +
            $"ash_field_source_events={AshFieldSourceEventCount} " +
            $"ash_field_contaminated_burn_sources={AshFieldContaminatedBurnSourceCellCount} " +
            $"ash_field_contaminated_affected_cells={AshFieldContaminatedAffectedCellCount} " +
            $"ash_field_new_cells={AshFieldNewAshCellCount} " +
            $"ash_field_fertile_cells={AshFieldFertileAshCellCount} " +
            $"ash_field_spent_cells={AshFieldSpentAshCellCount} " +
            $"ash_field_tainted_cells={AshFieldTaintedAshCellCount} " +
            $"ash_field_decayed_cells={AshFieldDecayedAshCellCount} " +
            $"ash_field_growth_candidate_cells={AshFieldGrowthCandidateCellCount} " +
            $"ash_field_growth_applied_growables={AshFieldGrowthAppliedGrowableCount} " +
            $"ash_field_growth_skipped_tainted_cells={AshFieldGrowthSkippedTaintedCellCount} " +
            $"ash_field_growth_unsupported_growables={AshFieldGrowthUnsupportedGrowableCount} " +
            $"ash_field_persistence_saves={AshFieldPersistenceSaveCount} " +
            $"ash_field_persistence_loads={AshFieldPersistenceLoadCount} " +
            $"alerts={AlertCount} " +
            $"max_heat={MaxHeat}";
    }
}
