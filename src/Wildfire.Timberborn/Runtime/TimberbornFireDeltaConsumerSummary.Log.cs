using System.Text;

namespace Wildfire.Timberborn.Runtime;

public readonly partial record struct TimberbornFireDeltaConsumerSummary
{
    // Preserve the existing step log schema and order. The three plant and
    // growth failure counters are available on the summary only.
    public string ToLogToken()
    {
        var log = new StringBuilder(6144);
        log.Append("wildfire_timberborn_delta_consumer_completed");
        AppendStep(log);
        AppendBuildings(log);
        AppendPlants(log);
        AppendStorage(log);
        AppendExplosives(log);
        AppendInfrastructure(log);
        AppendAsh(log);
        log.Append(" alerts=").Append(AlertCount);
        log.Append(" max_heat=").Append(MaxHeat);
        return log.ToString();
    }

    private void AppendStep(StringBuilder log)
    {
        log.Append(" tick=").Append(Tick);
        log.Append(" changed_cells=").Append(ChangedCellCount);
        log.Append(" debug_visual_updated_cells=").Append(DebugVisualUpdatedCellCount);
        log.Append(" debug_visual_cells=").Append(DebugVisualCellCount);
        log.Append(" started_burning=").Append(StartedBurningCount);
        log.Append(" stopped_burning=").Append(StoppedBurningCount);
        log.Append(" fuel_depleted=").Append(FuelDepletedCount);
        log.Append(" heat_changed=").Append(HeatChangedCount);
        log.Append(" water_changed=").Append(WaterChangedCount);
        log.Append(" visual_effect_events=").Append(VisualEffectEventCount);
        log.Append(" visual_effect_failures=").Append(VisualEffectFailureCount);
        log.Append(" gameplay_consequences=").Append(GameplayConsequenceCount);
    }

    private void AppendBuildings(StringBuilder log)
    {
        log.Append(" building_burnout_considered_deltas=").Append(BuildingBurnoutConsideredDeltaCount);
        log.Append(" building_burnout_matched_cells=").Append(BuildingBurnoutMatchedCellCount);
        log.Append(" building_burnout_applied_consequences=").Append(BuildingBurnoutAppliedConsequenceCount);
        log.Append(" structure_burn_damage_rollback_considered_deltas=").Append(StructureBurnDamageRollbackConsideredDeltaCount);
        log.Append(" structure_burn_damage_rollback_matched_structure_cells=").Append(StructureBurnDamageRollbackMatchedStructureCellCount);
        log.Append(" structure_burn_damage_rollback_duplicate_structure_targets_suppressed=").Append(StructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount);
        log.Append(" structure_burn_damage_rollback_zero_burnable_capacity_targets=").Append(StructureBurnDamageRollbackZeroBurnableCapacityTargetCount);
        log.Append(" structure_burn_damage_rollback_material_value_lost=").Append(StructureBurnDamageRollbackMaterialValueLost);
        log.Append(" structure_burn_damage_rollback_closed_structures=").Append(StructureBurnDamageRollbackClosedStructureCount);
        log.Append(" structure_burn_damage_rollback_repair_blocked=").Append(StructureBurnDamageRollbackRepairBlockedCount);
        log.Append(" structure_burn_damage_rollback_repair_eligible=").Append(StructureBurnDamageRollbackRepairEligibleCount);
        log.Append(" structure_burn_damage_rollback_stage_scorched=").Append(StructureBurnDamageRollbackScorchedStageCount);
        log.Append(" structure_burn_damage_rollback_stage_partial_construction=").Append(StructureBurnDamageRollbackPartialConstructionStageCount);
        log.Append(" structure_burn_damage_rollback_stage_unfinished=").Append(StructureBurnDamageRollbackUnfinishedStageCount);
        log.Append(" structure_burn_damage_rollback_visual_applied=").Append(StructureBurnDamageRollbackVisualRollbackAppliedCount);
        log.Append(" structure_burn_damage_rollback_construction_phase_entered=").Append(StructureBurnDamageRollbackConstructionPhaseEnteredCount);
        log.Append(" structure_burn_damage_rollback_total_damage_applied=").Append(StructureBurnDamageRollbackTotalDamageApplied);
        log.Append(" burn_damage_considered_cells=").Append(BurnDamageConsideredCellCount);
        log.Append(" burn_damage_candidate_cells=").Append(BurnDamageDamageCandidateCellCount);
        log.Append(" burn_damage_resolved_target_cells=").Append(BurnDamageResolvedTargetCellCount);
        log.Append(" burn_damage_unresolved_cells=").Append(BurnDamageUnresolvedCellCount);
        log.Append(" burn_damage_duplicate_cells_suppressed=").Append(BurnDamageDuplicateCellSuppressedCount);
        log.Append(" burn_damage_applied_targets=").Append(BurnDamageAppliedTargetCount);
        log.Append(" burn_damage_total_damage_applied=").Append(BurnDamageTotalDamageApplied);
        log.Append(" burn_damage_persistence_writes=").Append(BurnDamagePersistenceWriteCount);
    }

    private void AppendPlants(StringBuilder log)
    {
        log.Append(" crop_burn_considered_targets=").Append(CropBurnConsideredTargetCount);
        log.Append(" crop_burn_burnable_targets=").Append(CropBurnBurnableTargetCount);
        log.Append(" crop_burn_yield_lost=").Append(CropBurnYieldLost);
        log.Append(" crop_burn_killed_crops=").Append(CropBurnKilledCropCount);
        log.Append(" crop_burn_visual_state_updates=").Append(CropBurnVisualStateUpdateCount);
        log.Append(" crop_burn_coalesced_cells=").Append(CropBurnCoalescedCellCount);
        log.Append(" crop_burn_unmapped_targets=").Append(CropBurnUnmappedTargetCount);
        log.Append(" crop_burn_unknown_harvest_resources=").Append(CropBurnUnknownHarvestResourceCount);
        log.Append(" crop_burn_non_burnable_targets=").Append(CropBurnNonBurnableTargetCount);
        log.Append(" tree_burn_considered_targets=").Append(TreeBurnConsideredTargetCount);
        log.Append(" tree_burn_burnable_targets=").Append(TreeBurnBurnableTargetCount);
        log.Append(" tree_burn_yield_lost=").Append(TreeBurnYieldLost);
        log.Append(" tree_burn_killed_trees=").Append(TreeBurnKilledTreeCount);
        log.Append(" tree_burn_visual_state_updates=").Append(TreeBurnVisualStateUpdateCount);
        log.Append(" tree_burn_coalesced_cells=").Append(TreeBurnCoalescedCellCount);
        log.Append(" tree_burn_unmapped_targets=").Append(TreeBurnUnmappedTargetCount);
        log.Append(" tree_burn_unknown_cuttable_resources=").Append(TreeBurnUnknownCuttableResourceCount);
        log.Append(" tree_burn_non_burnable_targets=").Append(TreeBurnNonBurnableTargetCount);
    }

    private void AppendStorage(StringBuilder log)
    {
        log.Append(" stored_good_burn_considered_deltas=").Append(StoredGoodBurnConsideredDeltaCount);
        log.Append(" stored_good_burn_matched_storage_cells=").Append(StoredGoodBurnMatchedStorageCellCount);
        log.Append(" stored_good_burn_duplicate_storage_targets_suppressed=").Append(StoredGoodBurnDuplicateStorageTargetSuppressedCount);
        log.Append(" stored_good_burnable_stacks=").Append(StoredGoodBurnableStackCount);
        log.Append(" stored_good_burn_destroyed_items=").Append(StoredGoodBurnDestroyedItemCount);
        log.Append(" stored_good_burn_hazardous_goods=").Append(StoredGoodBurnHazardousGoodCount);
        log.Append(" stored_good_burn_unknown_resources=").Append(StoredGoodBurnUnknownResourceCount);
        log.Append(" stored_good_burn_skipped_non_burnable_items=").Append(StoredGoodBurnSkippedNonBurnableItemCount);
    }

    private void AppendExplosives(StringBuilder log)
    {
        log.Append(" explosive_infrastructure_considered_deltas=").Append(ExplosiveInfrastructureConsideredDeltaCount);
        log.Append(" explosive_infrastructure_matched_target_cells=").Append(ExplosiveInfrastructureMatchedTargetCellCount);
        log.Append(" explosive_infrastructure_duplicate_targets_suppressed=").Append(ExplosiveInfrastructureDuplicateTargetSuppressedCount);
        log.Append(" explosive_infrastructure_armed_targets=").Append(ExplosiveInfrastructureArmedTargetCount);
        log.Append(" explosive_infrastructure_triggered_targets=").Append(ExplosiveInfrastructureTriggeredTargetCount);
        log.Append(" explosive_infrastructure_native_triggered_targets=").Append(ExplosiveInfrastructureNativeTriggeredTargetCount);
        log.Append(" explosive_infrastructure_heat_pulse_cells=").Append(ExplosiveInfrastructureHeatPulseCellCount);
        log.Append(" explosive_infrastructure_skipped_setting_disabled=").Append(ExplosiveInfrastructureSkippedSettingDisabledCount);
        log.Append(" explosive_infrastructure_skipped_already_triggered=").Append(ExplosiveInfrastructureSkippedAlreadyTriggeredCount);
        log.Append(" explosive_infrastructure_last_triggered_depth=").Append(ExplosiveInfrastructureLastTriggeredDepth);
        log.Append(" detonator_fire_safety_considered_deltas=").Append(DetonatorFireSafetyConsideredDeltaCount);
        log.Append(" detonator_fire_safety_matched_target_cells=").Append(DetonatorFireSafetyMatchedTargetCellCount);
        log.Append(" detonator_fire_safety_duplicate_targets_suppressed=").Append(DetonatorFireSafetyDuplicateTargetSuppressedCount);
        log.Append(" detonator_fire_safety_disabled_targets=").Append(DetonatorFireSafetyDisabledTargetCount);
        log.Append(" detonator_fire_safety_armed_targets=").Append(DetonatorFireSafetyArmedTargetCount);
        log.Append(" detonator_fire_safety_skipped_setting_disabled=").Append(DetonatorFireSafetySkippedSettingDisabledCount);
        log.Append(" detonator_fire_safety_recoverability_preserved=").Append(DetonatorFireSafetyRecoverabilityPreservedCount);
        log.Append(" detonator_fire_safety_recoverability_unknown=").Append(DetonatorFireSafetyRecoverabilityUnknownCount);
    }

    private void AppendInfrastructure(StringBuilder log)
    {
        log.Append(" tunnel_fire_considered_deltas=").Append(TunnelFireConsideredDeltaCount);
        log.Append(" tunnel_fire_matched_target_cells=").Append(TunnelFireMatchedTargetCellCount);
        log.Append(" tunnel_fire_duplicate_targets_suppressed=").Append(TunnelFireDuplicateTargetSuppressedCount);
        log.Append(" tunnel_fire_unstable_targets=").Append(TunnelFireUnstableTargetCount);
        log.Append(" tunnel_fire_native_explode_attempted=").Append(TunnelFireNativeExplodeAttemptedCount);
        log.Append(" tunnel_fire_native_explode_applied=").Append(TunnelFireNativeExplodeAppliedCount);
        log.Append(" tunnel_fire_destruction_deferred=").Append(TunnelFireDestructionDeferredCount);
        log.Append(" tunnel_fire_skipped_setting_disabled=").Append(TunnelFireSkippedSettingDisabledCount);
        log.Append(" tunnel_fire_recoverability_preserved=").Append(TunnelFireRecoverabilityPreservedCount);
        log.Append(" tunnel_fire_recoverability_unknown=").Append(TunnelFireRecoverabilityUnknownCount);
        log.Append(" path_infrastructure_considered_deltas=").Append(PathInfrastructureConsideredDeltaCount);
        log.Append(" path_infrastructure_matched_target_cells=").Append(PathInfrastructureMatchedTargetCellCount);
        log.Append(" path_infrastructure_duplicate_targets_suppressed=").Append(PathInfrastructureDuplicateTargetSuppressedCount);
        log.Append(" path_infrastructure_zero_cost_targets=").Append(PathInfrastructureZeroCostTargetCount);
        log.Append(" path_infrastructure_damaged_targets=").Append(PathInfrastructureDamagedTargetCount);
        log.Append(" path_infrastructure_blocked_targets=").Append(PathInfrastructureBlockedTargetCount);
        log.Append(" path_infrastructure_repair_eligible_targets=").Append(PathInfrastructureRepairEligibleTargetCount);
        log.Append(" path_infrastructure_total_damage_applied=").Append(PathInfrastructureTotalDamageApplied);
        log.Append(" power_infrastructure_considered_deltas=").Append(PowerInfrastructureConsideredDeltaCount);
        log.Append(" power_infrastructure_matched_target_cells=").Append(PowerInfrastructureMatchedTargetCellCount);
        log.Append(" power_infrastructure_duplicate_targets_suppressed=").Append(PowerInfrastructureDuplicateTargetSuppressedCount);
        log.Append(" power_infrastructure_metal_only_noop_targets=").Append(PowerInfrastructureMetalOnlyNoOpTargetCount);
        log.Append(" power_infrastructure_damaged_targets=").Append(PowerInfrastructureDamagedTargetCount);
        log.Append(" power_infrastructure_disabled_or_disconnected_targets=").Append(PowerInfrastructureDisabledOrDisconnectedTargetCount);
        log.Append(" power_infrastructure_repair_eligible_targets=").Append(PowerInfrastructureRepairEligibleTargetCount);
        log.Append(" power_infrastructure_total_damage_applied=").Append(PowerInfrastructureTotalDamageApplied);
        log.Append(" water_infrastructure_considered_deltas=").Append(WaterInfrastructureConsideredDeltaCount);
        log.Append(" water_infrastructure_matched_target_cells=").Append(WaterInfrastructureMatchedTargetCellCount);
        log.Append(" water_infrastructure_duplicate_targets_suppressed=").Append(WaterInfrastructureDuplicateTargetSuppressedCount);
        log.Append(" water_infrastructure_inert_material_noop_targets=").Append(WaterInfrastructureInertMaterialNoOpTargetCount);
        log.Append(" water_infrastructure_difficult_to_burn_noop_targets=").Append(WaterInfrastructureDifficultToBurnNoOpTargetCount);
        log.Append(" water_infrastructure_burnable_material_value=").Append(WaterInfrastructureBurnableMaterialValue);
        log.Append(" water_infrastructure_damaged_targets=").Append(WaterInfrastructureDamagedTargetCount);
        log.Append(" water_infrastructure_water_state_mutation_attempts=").Append(WaterInfrastructureWaterStateMutationAttemptCount);
        log.Append(" water_infrastructure_repair_eligible_targets=").Append(WaterInfrastructureRepairEligibleTargetCount);
        log.Append(" water_infrastructure_total_damage_applied=").Append(WaterInfrastructureTotalDamageApplied);
    }

    private void AppendAsh(StringBuilder log)
    {
        log.Append(" ash_field_source_events=").Append(AshFieldSourceEventCount);
        log.Append(" ash_field_contaminated_burn_sources=").Append(AshFieldContaminatedBurnSourceCellCount);
        log.Append(" ash_field_contaminated_affected_cells=").Append(AshFieldContaminatedAffectedCellCount);
        log.Append(" ash_field_new_cells=").Append(AshFieldNewAshCellCount);
        log.Append(" ash_field_fertile_cells=").Append(AshFieldFertileAshCellCount);
        log.Append(" ash_field_spent_cells=").Append(AshFieldSpentAshCellCount);
        log.Append(" ash_field_tainted_cells=").Append(AshFieldTaintedAshCellCount);
        log.Append(" ash_field_decayed_cells=").Append(AshFieldDecayedAshCellCount);
        log.Append(" ash_field_growth_candidate_cells=").Append(AshFieldGrowthCandidateCellCount);
        log.Append(" ash_field_growth_applied_growables=").Append(AshFieldGrowthAppliedGrowableCount);
        log.Append(" ash_field_growth_skipped_tainted_cells=").Append(AshFieldGrowthSkippedTaintedCellCount);
        log.Append(" ash_field_growth_unsupported_growables=").Append(AshFieldGrowthUnsupportedGrowableCount);
        log.Append(" ash_field_persistence_saves=").Append(AshFieldPersistenceSaveCount);
        log.Append(" ash_field_persistence_loads=").Append(AshFieldPersistenceLoadCount);
    }
}
