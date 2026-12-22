namespace Wildfire.Timberborn.Qa;

public sealed record TimberbornQaCommandResult(
    string Command,
    bool Success,
    string Status,
    TimberbornQaCommandState State,
    IReadOnlyList<string> KnownCommands,
    string Message)
{
    public string ResultToken =>
        "wildfire_command_result " +
        $"command={TimberbornLog.FormatToken(Command)} " +
        $"success={Success.ToString().ToLowerInvariant()} " +
        $"status={Status} " +
        "bridge_alive=true " +
        $"wildfire_enabled={State.WildfireEnabled.ToString().ToLowerInvariant()} " +
        $"visual_intensity_percent={State.VisualIntensityPercent} " +
        $"visual_debug_visibility={TimberbornLog.FormatToken(State.VisualDebugVisibility)} " +
        $"visual_debug_overlay_enabled={State.VisualDebugOverlayEnabled.ToString().ToLowerInvariant()} " +
        $"runtime_loaded={State.IsGameContextRuntimeLoaded.ToString().ToLowerInvariant()} " +
        $"loaded_game_ready={State.IsLoadedGameReady.ToString().ToLowerInvariant()} " +
        $"simulator_integrated={State.IsSimulatorIntegrated.ToString().ToLowerInvariant()} " +
        $"width={FormatNumber(State.Width)} " +
        $"height={FormatNumber(State.Height)} " +
        $"depth={FormatNumber(State.Depth)} " +
        $"tick_count={FormatNumber(State.TickCount)} " +
        $"queued_changes={FormatNumber(State.QueuedChangeCount)} " +
        $"last_delta_count={FormatNumber(State.LastDeltaCount)} " +
        $"last_delta_consumer_changed_cells={FormatNumber(State.LastDeltaConsumerChangedCellCount)} " +
        $"last_delta_consumer_debug_visual_updated_cells={FormatNumber(State.LastDeltaConsumerDebugVisualUpdatedCellCount)} " +
        $"last_delta_consumer_debug_visual_cells={FormatNumber(State.LastDeltaConsumerDebugVisualCellCount)} " +
        $"last_delta_consumer_started_burning={FormatNumber(State.LastDeltaConsumerStartedBurningCount)} " +
        $"last_delta_consumer_fuel_depleted={FormatNumber(State.LastDeltaConsumerFuelDepletedCount)} " +
        $"last_delta_consumer_water_changed={FormatNumber(State.LastDeltaConsumerWaterChangedCount)} " +
        $"last_positive_water_changed_tick={FormatNumber(State.LastPositiveWaterChangedTick)} " +
        $"last_positive_water_changed_count={FormatNumber(State.LastPositiveWaterChangedCount)} " +
        $"last_delta_consumer_visual_effect_events={FormatNumber(State.LastDeltaConsumerVisualEffectEventCount)} " +
        $"last_delta_consumer_visual_effect_failures={FormatNumber(State.LastDeltaConsumerVisualEffectFailureCount)} " +
        $"last_delta_consumer_gameplay_consequences={FormatNumber(State.LastDeltaConsumerGameplayConsequenceCount)} " +
        $"last_delta_consumer_building_burnout_considered_deltas={FormatNumber(State.LastDeltaConsumerBuildingBurnoutConsideredDeltaCount)} " +
        $"last_delta_consumer_building_burnout_matched_cells={FormatNumber(State.LastDeltaConsumerBuildingBurnoutMatchedCellCount)} " +
        $"last_delta_consumer_building_burnout_applied_consequences={FormatNumber(State.LastDeltaConsumerBuildingBurnoutAppliedConsequenceCount)} " +
        $"burn_damage_registered_targets={FormatNumber(State.BurnDamageRegisteredTargetCount)} " +
        $"burn_damage_registered_owned_cells={FormatNumber(State.BurnDamageRegisteredOwnedCellCount)} " +
        $"burn_damage_registered_unknown_specs={FormatNumber(State.BurnDamageRegisteredUnknownSpecCount)} " +
        $"burn_damage_registered_missing_resources={FormatNumber(State.BurnDamageRegisteredMissingResourceCount)} " +
        $"burn_damage_registered_total_capacity={FormatNumber(State.BurnDamageRegisteredTotalCapacity)} " +
        $"burn_damage_registered_zero_capacity_targets={FormatNumber(State.BurnDamageRegisteredZeroCapacityTargetCount)} " +
        $"burn_damage_registered_crop_burn_targets={FormatNumber(State.BurnDamageRegisteredCropBurnTargetCount)} " +
        $"burn_damage_registered_crop_burn_owned_cells={FormatNumber(State.BurnDamageRegisteredCropBurnOwnedCellCount)} " +
        $"burn_damage_registered_tree_burn_targets={FormatNumber(State.BurnDamageRegisteredTreeBurnTargetCount)} " +
        $"burn_damage_registered_tree_burn_owned_cells={FormatNumber(State.BurnDamageRegisteredTreeBurnOwnedCellCount)} " +
        $"qa_delta_stimulus_target_index={FormatNumber(State.QaDeltaStimulusTargetCellIndex)} " +
        $"qa_delta_stimulus_target_x={FormatNumber(State.QaDeltaStimulusTargetX)} " +
        $"qa_delta_stimulus_target_y={FormatNumber(State.QaDeltaStimulusTargetY)} " +
        $"qa_delta_stimulus_target_z={FormatNumber(State.QaDeltaStimulusTargetZ)} " +
        $"qa_delta_stimulus_target_source={TimberbornLog.FormatToken(State.QaDeltaStimulusTargetSource)} " +
        $"qa_delta_stimulus_sustained_heat_set_cell={FormatNumber(State.QaDeltaStimulusSustainedHeatSetCell)} " +
        $"qa_delta_stimulus_sustained_heat_requested_cycles={FormatNumber(State.QaDeltaStimulusSustainedHeatRequestedCycleCount)} " +
        $"qa_delta_stimulus_sustained_heat_completed_cycles={FormatNumber(State.QaDeltaStimulusSustainedHeatCompletedCycleCount)} " +
        $"qa_delta_stimulus_sustained_heat_remaining_cycles={FormatNumber(State.QaDeltaStimulusSustainedHeatRemainingCycleCount)} " +
        $"qa_delta_stimulus_sustained_heat_queued_cycle={FormatNumber(State.QaDeltaStimulusSustainedHeatQueuedCycleNumber)} " +
        $"qa_delta_stimulus_sustained_heat_last_completed_tick={FormatNumber(State.QaDeltaStimulusSustainedHeatLastCompletedTick)} " +
        $"qa_delta_stimulus_sustained_heat_active={State.QaDeltaStimulusSustainedHeatActive.ToString().ToLowerInvariant()} " +
        $"selected_crop_target_state={TimberbornLog.FormatToken(State.SelectedCropTargetSelectionState)} " +
        $"selected_crop_target_object_type={TimberbornLog.FormatToken(State.SelectedCropTargetObjectType)} " +
        $"selected_crop_target_object_name={TimberbornLog.FormatToken(State.SelectedCropTargetObjectName)} " +
        $"selected_crop_target_block_object={TimberbornLog.FormatToken(State.SelectedCropTargetBlockObjectName)} " +
        $"selected_crop_target_component_count={FormatNumber(State.SelectedCropTargetComponentCount)} " +
        $"selected_crop_target_components={TimberbornLog.FormatToken(State.SelectedCropTargetComponentTypes)} " +
        $"selected_crop_target_occupied_cells={FormatNumber(State.SelectedCropTargetOccupiedCellCount)} " +
        $"selected_crop_target_occupied_in_grid_cells={FormatNumber(State.SelectedCropTargetOccupiedInGridCellCount)} " +
        $"selected_crop_target_yield_debug={TimberbornLog.FormatToken(State.SelectedCropTargetYieldDebug)} " +
        $"selected_crop_target_failure={TimberbornLog.FormatToken(State.SelectedCropTargetFailureReason)} " +
        $"last_delta_consumer_crop_burn_considered_targets={FormatNumber(State.LastDeltaConsumerCropBurnConsideredTargetCount)} " +
        $"last_delta_consumer_crop_burn_burnable_targets={FormatNumber(State.LastDeltaConsumerCropBurnBurnableTargetCount)} " +
        $"last_delta_consumer_crop_burn_yield_lost={FormatNumber(State.LastDeltaConsumerCropBurnYieldLost)} " +
        $"last_delta_consumer_crop_burn_killed_crops={FormatNumber(State.LastDeltaConsumerCropBurnKilledCropCount)} " +
        $"last_delta_consumer_crop_burn_visual_state_updates={FormatNumber(State.LastDeltaConsumerCropBurnVisualStateUpdateCount)} " +
        $"last_delta_consumer_crop_burn_coalesced_cells={FormatNumber(State.LastDeltaConsumerCropBurnCoalescedCellCount)} " +
        $"last_delta_consumer_crop_burn_unmapped_targets={FormatNumber(State.LastDeltaConsumerCropBurnUnmappedTargetCount)} " +
        $"last_delta_consumer_crop_burn_unknown_harvest_resources={FormatNumber(State.LastDeltaConsumerCropBurnUnknownHarvestResourceCount)} " +
        $"last_delta_consumer_crop_burn_non_burnable_targets={FormatNumber(State.LastDeltaConsumerCropBurnNonBurnableTargetCount)} " +
        $"last_delta_consumer_tree_burn_considered_targets={FormatNumber(State.LastDeltaConsumerTreeBurnConsideredTargetCount)} " +
        $"last_delta_consumer_tree_burn_burnable_targets={FormatNumber(State.LastDeltaConsumerTreeBurnBurnableTargetCount)} " +
        $"last_delta_consumer_tree_burn_yield_lost={FormatNumber(State.LastDeltaConsumerTreeBurnYieldLost)} " +
        $"last_delta_consumer_tree_burn_killed_trees={FormatNumber(State.LastDeltaConsumerTreeBurnKilledTreeCount)} " +
        $"last_delta_consumer_tree_burn_visual_state_updates={FormatNumber(State.LastDeltaConsumerTreeBurnVisualStateUpdateCount)} " +
        $"last_delta_consumer_tree_burn_coalesced_cells={FormatNumber(State.LastDeltaConsumerTreeBurnCoalescedCellCount)} " +
        $"last_delta_consumer_tree_burn_unmapped_targets={FormatNumber(State.LastDeltaConsumerTreeBurnUnmappedTargetCount)} " +
        $"last_delta_consumer_tree_burn_unknown_cuttable_resources={FormatNumber(State.LastDeltaConsumerTreeBurnUnknownCuttableResourceCount)} " +
        $"last_delta_consumer_tree_burn_non_burnable_targets={FormatNumber(State.LastDeltaConsumerTreeBurnNonBurnableTargetCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_considered_deltas={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackConsideredDeltaCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_matched_structure_cells={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackMatchedStructureCellCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_duplicate_structure_targets_suppressed={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_zero_burnable_capacity_targets={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackZeroBurnableCapacityTargetCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_material_value_lost={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackMaterialValueLost)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_closed_structures={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackClosedStructureCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_repair_blocked={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackRepairBlockedCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_repair_eligible={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackRepairEligibleCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_stage_scorched={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackScorchedStageCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_stage_partial_construction={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackPartialConstructionStageCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_stage_unfinished={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackUnfinishedStageCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_visual_applied={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackVisualRollbackAppliedCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_construction_phase_entered={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackConstructionPhaseEnteredCount)} " +
        $"last_delta_consumer_structure_burn_damage_rollback_total_damage_applied={FormatNumber(State.LastDeltaConsumerStructureBurnDamageRollbackTotalDamageApplied)} " +
        $"last_delta_consumer_burn_damage_considered_cells={FormatNumber(State.LastDeltaConsumerBurnDamageConsideredCellCount)} " +
        $"last_delta_consumer_burn_damage_candidate_cells={FormatNumber(State.LastDeltaConsumerBurnDamageDamageCandidateCellCount)} " +
        $"last_delta_consumer_burn_damage_resolved_target_cells={FormatNumber(State.LastDeltaConsumerBurnDamageResolvedTargetCellCount)} " +
        $"last_delta_consumer_burn_damage_unresolved_cells={FormatNumber(State.LastDeltaConsumerBurnDamageUnresolvedCellCount)} " +
        $"last_delta_consumer_burn_damage_duplicate_cells_suppressed={FormatNumber(State.LastDeltaConsumerBurnDamageDuplicateCellSuppressedCount)} " +
        $"last_delta_consumer_burn_damage_applied_targets={FormatNumber(State.LastDeltaConsumerBurnDamageAppliedTargetCount)} " +
        $"last_delta_consumer_burn_damage_total_damage_applied={FormatNumber(State.LastDeltaConsumerBurnDamageTotalDamageApplied)} " +
        $"last_delta_consumer_burn_damage_persistence_writes={FormatNumber(State.LastDeltaConsumerBurnDamagePersistenceWriteCount)} " +
        $"last_positive_building_burnout_applied_tick={FormatNumber(State.LastPositiveBuildingBurnoutAppliedTick)} " +
        $"last_positive_building_burnout_applied_count={FormatNumber(State.LastPositiveBuildingBurnoutAppliedCount)} " +
        $"last_positive_burn_damage_applied_tick={FormatNumber(State.LastPositiveBurnDamageAppliedTick)} " +
        $"last_positive_burn_damage_applied_targets={FormatNumber(State.LastPositiveBurnDamageAppliedTargetCount)} " +
        $"last_positive_burn_damage_total_damage_applied={FormatNumber(State.LastPositiveBurnDamageTotalDamageApplied)} " +
        $"last_positive_structure_burn_damage_rollback_tick={FormatNumber(State.LastPositiveStructureBurnDamageRollbackTick)} " +
        $"last_positive_structure_burn_damage_rollback_stage_unfinished={FormatNumber(State.LastPositiveStructureBurnDamageRollbackUnfinishedStageCount)} " +
        $"last_positive_structure_burn_damage_rollback_construction_phase_entered={FormatNumber(State.LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount)} " +
        $"last_positive_structure_burn_damage_rollback_total_damage_applied={FormatNumber(State.LastPositiveStructureBurnDamageRollbackTotalDamageApplied)} " +
        $"last_delta_consumer_stored_good_burn_considered_deltas={FormatNumber(State.LastDeltaConsumerStoredGoodBurnConsideredDeltaCount)} " +
        $"last_delta_consumer_stored_good_burn_matched_storage_cells={FormatNumber(State.LastDeltaConsumerStoredGoodBurnMatchedStorageCellCount)} " +
        $"last_delta_consumer_stored_good_burn_duplicate_storage_targets_suppressed={FormatNumber(State.LastDeltaConsumerStoredGoodBurnDuplicateStorageTargetSuppressedCount)} " +
        $"last_delta_consumer_stored_good_burnable_stacks={FormatNumber(State.LastDeltaConsumerStoredGoodBurnableStackCount)} " +
        $"last_delta_consumer_stored_good_burn_destroyed_items={FormatNumber(State.LastDeltaConsumerStoredGoodBurnDestroyedItemCount)} " +
        $"last_delta_consumer_stored_good_burn_hazardous_goods={FormatNumber(State.LastDeltaConsumerStoredGoodBurnHazardousGoodCount)} " +
        $"last_delta_consumer_stored_good_burn_unknown_resources={FormatNumber(State.LastDeltaConsumerStoredGoodBurnUnknownResourceCount)} " +
        $"last_delta_consumer_stored_good_burn_skipped_non_burnable_items={FormatNumber(State.LastDeltaConsumerStoredGoodBurnSkippedNonBurnableItemCount)} " +
        $"last_delta_consumer_explosive_infrastructure_considered_deltas={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureConsideredDeltaCount)} " +
        $"last_delta_consumer_explosive_infrastructure_matched_target_cells={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureMatchedTargetCellCount)} " +
        $"last_delta_consumer_explosive_infrastructure_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_explosive_infrastructure_armed_targets={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureArmedTargetCount)} " +
        $"last_delta_consumer_explosive_infrastructure_triggered_targets={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureTriggeredTargetCount)} " +
        $"last_delta_consumer_explosive_infrastructure_native_triggered_targets={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureNativeTriggeredTargetCount)} " +
        $"last_delta_consumer_explosive_infrastructure_heat_pulse_cells={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureHeatPulseCellCount)} " +
        $"last_delta_consumer_explosive_infrastructure_skipped_setting_disabled={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureSkippedSettingDisabledCount)} " +
        $"last_delta_consumer_explosive_infrastructure_skipped_already_triggered={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureSkippedAlreadyTriggeredCount)} " +
        $"last_delta_consumer_explosive_infrastructure_last_triggered_depth={FormatNumber(State.LastDeltaConsumerExplosiveInfrastructureLastTriggeredDepth)} " +
        $"last_delta_consumer_detonator_fire_safety_considered_deltas={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyConsideredDeltaCount)} " +
        $"last_delta_consumer_detonator_fire_safety_matched_target_cells={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyMatchedTargetCellCount)} " +
        $"last_delta_consumer_detonator_fire_safety_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_detonator_fire_safety_disabled_targets={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyDisabledTargetCount)} " +
        $"last_delta_consumer_detonator_fire_safety_armed_targets={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyArmedTargetCount)} " +
        $"last_delta_consumer_detonator_fire_safety_skipped_setting_disabled={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetySkippedSettingDisabledCount)} " +
        $"last_delta_consumer_detonator_fire_safety_recoverability_preserved={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyRecoverabilityPreservedCount)} " +
        $"last_delta_consumer_detonator_fire_safety_recoverability_unknown={FormatNumber(State.LastDeltaConsumerDetonatorFireSafetyRecoverabilityUnknownCount)} " +
        $"last_delta_consumer_tunnel_fire_considered_deltas={FormatNumber(State.LastDeltaConsumerTunnelFireConsideredDeltaCount)} " +
        $"last_delta_consumer_tunnel_fire_matched_target_cells={FormatNumber(State.LastDeltaConsumerTunnelFireMatchedTargetCellCount)} " +
        $"last_delta_consumer_tunnel_fire_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerTunnelFireDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_tunnel_fire_unstable_targets={FormatNumber(State.LastDeltaConsumerTunnelFireUnstableTargetCount)} " +
        $"last_delta_consumer_tunnel_fire_native_explode_attempted={FormatNumber(State.LastDeltaConsumerTunnelFireNativeExplodeAttemptedCount)} " +
        $"last_delta_consumer_tunnel_fire_native_explode_applied={FormatNumber(State.LastDeltaConsumerTunnelFireNativeExplodeAppliedCount)} " +
        $"last_delta_consumer_tunnel_fire_destruction_deferred={FormatNumber(State.LastDeltaConsumerTunnelFireDestructionDeferredCount)} " +
        $"last_delta_consumer_tunnel_fire_skipped_setting_disabled={FormatNumber(State.LastDeltaConsumerTunnelFireSkippedSettingDisabledCount)} " +
        $"last_delta_consumer_tunnel_fire_recoverability_preserved={FormatNumber(State.LastDeltaConsumerTunnelFireRecoverabilityPreservedCount)} " +
        $"last_delta_consumer_tunnel_fire_recoverability_unknown={FormatNumber(State.LastDeltaConsumerTunnelFireRecoverabilityUnknownCount)} " +
        $"last_delta_consumer_path_infrastructure_considered_deltas={FormatNumber(State.LastDeltaConsumerPathInfrastructureConsideredDeltaCount)} " +
        $"last_delta_consumer_path_infrastructure_matched_target_cells={FormatNumber(State.LastDeltaConsumerPathInfrastructureMatchedTargetCellCount)} " +
        $"last_delta_consumer_path_infrastructure_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerPathInfrastructureDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_path_infrastructure_zero_cost_targets={FormatNumber(State.LastDeltaConsumerPathInfrastructureZeroCostTargetCount)} " +
        $"last_delta_consumer_path_infrastructure_damaged_targets={FormatNumber(State.LastDeltaConsumerPathInfrastructureDamagedTargetCount)} " +
        $"last_delta_consumer_path_infrastructure_blocked_targets={FormatNumber(State.LastDeltaConsumerPathInfrastructureBlockedTargetCount)} " +
        $"last_delta_consumer_path_infrastructure_repair_eligible_targets={FormatNumber(State.LastDeltaConsumerPathInfrastructureRepairEligibleTargetCount)} " +
        $"last_delta_consumer_path_infrastructure_total_damage_applied={FormatNumber(State.LastDeltaConsumerPathInfrastructureTotalDamageApplied)} " +
        $"last_delta_consumer_power_infrastructure_considered_deltas={FormatNumber(State.LastDeltaConsumerPowerInfrastructureConsideredDeltaCount)} " +
        $"last_delta_consumer_power_infrastructure_matched_target_cells={FormatNumber(State.LastDeltaConsumerPowerInfrastructureMatchedTargetCellCount)} " +
        $"last_delta_consumer_power_infrastructure_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerPowerInfrastructureDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_power_infrastructure_metal_only_noop_targets={FormatNumber(State.LastDeltaConsumerPowerInfrastructureMetalOnlyNoOpTargetCount)} " +
        $"last_delta_consumer_power_infrastructure_damaged_targets={FormatNumber(State.LastDeltaConsumerPowerInfrastructureDamagedTargetCount)} " +
        $"last_delta_consumer_power_infrastructure_disabled_or_disconnected_targets={FormatNumber(State.LastDeltaConsumerPowerInfrastructureDisabledOrDisconnectedTargetCount)} " +
        $"last_delta_consumer_power_infrastructure_repair_eligible_targets={FormatNumber(State.LastDeltaConsumerPowerInfrastructureRepairEligibleTargetCount)} " +
        $"last_delta_consumer_power_infrastructure_total_damage_applied={FormatNumber(State.LastDeltaConsumerPowerInfrastructureTotalDamageApplied)} " +
        $"last_delta_consumer_water_infrastructure_considered_deltas={FormatNumber(State.LastDeltaConsumerWaterInfrastructureConsideredDeltaCount)} " +
        $"last_delta_consumer_water_infrastructure_matched_target_cells={FormatNumber(State.LastDeltaConsumerWaterInfrastructureMatchedTargetCellCount)} " +
        $"last_delta_consumer_water_infrastructure_duplicate_targets_suppressed={FormatNumber(State.LastDeltaConsumerWaterInfrastructureDuplicateTargetSuppressedCount)} " +
        $"last_delta_consumer_water_infrastructure_inert_material_noop_targets={FormatNumber(State.LastDeltaConsumerWaterInfrastructureInertMaterialNoOpTargetCount)} " +
        $"last_delta_consumer_water_infrastructure_difficult_to_burn_noop_targets={FormatNumber(State.LastDeltaConsumerWaterInfrastructureDifficultToBurnNoOpTargetCount)} " +
        $"last_delta_consumer_water_infrastructure_burnable_material_value={FormatNumber(State.LastDeltaConsumerWaterInfrastructureBurnableMaterialValue)} " +
        $"last_delta_consumer_water_infrastructure_damaged_targets={FormatNumber(State.LastDeltaConsumerWaterInfrastructureDamagedTargetCount)} " +
        $"last_delta_consumer_water_infrastructure_water_state_mutation_attempts={FormatNumber(State.LastDeltaConsumerWaterInfrastructureWaterStateMutationAttemptCount)} " +
        $"last_delta_consumer_water_infrastructure_repair_eligible_targets={FormatNumber(State.LastDeltaConsumerWaterInfrastructureRepairEligibleTargetCount)} " +
        $"last_delta_consumer_water_infrastructure_total_damage_applied={FormatNumber(State.LastDeltaConsumerWaterInfrastructureTotalDamageApplied)} " +
        $"ash_field_entries={FormatNumber(State.AshFieldEntries)} " +
        $"ash_field_fertile_cells={FormatNumber(State.AshFieldFertileCells)} " +
        $"ash_field_spent_cells={FormatNumber(State.AshFieldSpentCells)} " +
        $"ash_field_tainted_cells={FormatNumber(State.AshFieldTaintedCells)} " +
        $"ash_field_contaminated_burn_sources={FormatNumber(State.AshFieldContaminatedBurnSources)} " +
        $"ash_field_contaminated_affected_cells={FormatNumber(State.AshFieldContaminatedAffectedCells)} " +
        $"ash_field_growth_candidate_cells={FormatNumber(State.AshFieldGrowthCandidateCells)} " +
        $"ash_field_growth_applied_growables={FormatNumber(State.AshFieldGrowthAppliedGrowables)} " +
        $"ash_field_growth_skipped_tainted_cells={FormatNumber(State.AshFieldGrowthSkippedTaintedCells)} " +
        $"contamination_fire_contaminated_burn_sources={FormatNumber(State.ContaminationFireContaminatedBurnSources)} " +
        $"contamination_fire_contaminated_affected_cells={FormatNumber(State.ContaminationFireContaminatedAffectedCells)} " +
        $"contamination_fire_contaminated_affected_map_cells={FormatNumber(State.ContaminationFireContaminatedAffectedMapCells)} " +
        $"contamination_fire_badwater_water_like_map_cells={FormatNumber(State.ContaminationFireBadwaterWaterLikeMapCells)} " +
        $"contamination_fire_contaminated_water_like_map_cells={FormatNumber(State.ContaminationFireContaminatedWaterLikeMapCells)} " +
        $"contamination_fire_badwater_suppression_inputs={FormatNumber(State.ContaminationFireBadwaterSuppressionInputs)} " +
        $"contamination_fire_contaminated_water_suppression_inputs={FormatNumber(State.ContaminationFireContaminatedWaterSuppressionInputs)} " +
        $"contamination_fire_toxic_smoke_cells={FormatNumber(State.ContaminationFireToxicSmokeCells)} " +
        $"contamination_fire_native_decontamination_attempts={FormatNumber(State.ContaminationFireNativeDecontaminationAttempts)} " +
        $"tainted_ash_poison_candidate_cells={FormatNumber(State.TaintedAshPoisonCandidateCells)} " +
        $"tainted_ash_poison_applied_cells={FormatNumber(State.TaintedAshPoisonAppliedCells)} " +
        $"tainted_ash_poison_outcome={State.TaintedAshPoisonOutcome ?? "unknown"} " +
        $"ash_water_washout_candidate_ash_cells={FormatNumber(State.AshWaterWashoutCandidateAshCells)} " +
        $"ash_water_washout_clean_ash_washed={FormatNumber(State.AshWaterWashoutCleanAshWashed)} " +
        $"ash_water_washout_tainted_ash_washed={FormatNumber(State.AshWaterWashoutTaintedAshWashed)} " +
        $"ash_water_washout_water_taint_attempts={FormatNumber(State.AshWaterWashoutWaterTaintAttempts)} " +
        $"ash_water_washout_water_taint_successes={FormatNumber(State.AshWaterWashoutWaterTaintSuccesses)} " +
        $"ash_water_washout_no_op_cells={FormatNumber(State.AshWaterWashoutNoOpCells)} " +
        $"fertile_ash_gatherer_posts={FormatNumber(State.FertileAshGathererPosts)} " +
        $"fertile_ash_collection_candidate_cells={FormatNumber(State.FertileAshCollectionCandidateCells)} " +
        $"fertile_ash_collection_reachable_cells={FormatNumber(State.FertileAshCollectionReachableCells)} " +
        $"fertile_ash_collected_goods={FormatNumber(State.FertileAshCollectedGoods)} " +
        $"fertile_ash_collection_depleted_cells={FormatNumber(State.FertileAshCollectionDepletedCells)} " +
        $"fertile_ash_collection_skipped_tainted_or_spent_cells={FormatNumber(State.FertileAshCollectionSkippedTaintedOrSpentCells)} " +
        $"last_delta_consumer_alerts={FormatNumber(State.LastDeltaConsumerAlertCount)} " +
        $"last_player_fire_alert_tick={FormatNumber(State.LastPlayerFireAlertTick)} " +
        $"last_player_fire_alert_started_fires={FormatNumber(State.LastPlayerFireAlertStartedFireCount)} " +
        $"last_player_fire_alert_fuel_spent={FormatNumber(State.LastPlayerFireAlertFuelSpentCount)} " +
        $"last_player_fire_alert_max_heat={FormatNumber(State.LastPlayerFireAlertMaxHeat)} " +
        $"player_fire_alert_notifications={FormatNumber(State.PlayerFireAlertNotificationCount)} " +
        $"player_fire_alert_presentation_failures={FormatNumber(State.PlayerFireAlertPresentationFailureCount)} " +
        $"player_fire_alert_notification_sent={State.PlayerFireAlertNotificationSent.ToString().ToLowerInvariant()} " +
        $"last_player_fire_alert_message={TimberbornLog.FormatToken(State.LastPlayerFireAlertMessage)} " +
        $"world_consequence_feedback_source_events={FormatNumber(State.WorldConsequenceFeedbackSourceEvents)} " +
        $"world_consequence_feedback_coalesced_events={FormatNumber(State.WorldConsequenceFeedbackCoalescedEvents)} " +
        $"world_consequence_feedback_active_fire_events={FormatNumber(State.WorldConsequenceFeedbackActiveFireEvents)} " +
        $"structure_on_fire_events_received={FormatNumber(State.StructureOnFireEventsReceived)} " +
        $"structure_on_fire_events_coalesced={FormatNumber(State.StructureOnFireEventsCoalesced)} " +
        $"structure_on_fire_notifications_sent={FormatNumber(State.StructureOnFireNotificationsSent)} " +
        $"structure_on_fire_notifications_throttled={FormatNumber(State.StructureOnFireNotificationsThrottled)} " +
        $"structure_on_fire_presentation_failures={FormatNumber(State.StructureOnFirePresentationFailures)} " +
        $"world_consequence_feedback_structure_on_fire_events={FormatNumber(State.WorldConsequenceFeedbackStructureOnFireEvents)} " +
        $"world_consequence_feedback_building_damage_closure_events={FormatNumber(State.WorldConsequenceFeedbackBuildingDamageClosureEvents)} " +
        $"world_consequence_feedback_plant_crop_resource_loss_events={FormatNumber(State.WorldConsequenceFeedbackPlantCropResourceLossEvents)} " +
        $"world_consequence_feedback_beaver_danger_death_events={FormatNumber(State.WorldConsequenceFeedbackBeaverDangerDeathEvents)} " +
        $"world_consequence_feedback_ash_aftermath_events={FormatNumber(State.WorldConsequenceFeedbackAshAftermathEvents)} " +
        $"world_consequence_feedback_notifications={FormatNumber(State.WorldConsequenceFeedbackNotifications)} " +
        $"world_consequence_feedback_active_fire_notifications={FormatNumber(State.WorldConsequenceFeedbackActiveFireNotifications)} " +
        $"world_consequence_feedback_structure_on_fire_notifications={FormatNumber(State.WorldConsequenceFeedbackStructureOnFireNotifications)} " +
        $"world_consequence_feedback_building_damage_closure_notifications={FormatNumber(State.WorldConsequenceFeedbackBuildingDamageClosureNotifications)} " +
        $"world_consequence_feedback_plant_crop_resource_loss_notifications={FormatNumber(State.WorldConsequenceFeedbackPlantCropResourceLossNotifications)} " +
        $"world_consequence_feedback_beaver_danger_death_notifications={FormatNumber(State.WorldConsequenceFeedbackBeaverDangerDeathNotifications)} " +
        $"world_consequence_feedback_ash_aftermath_notifications={FormatNumber(State.WorldConsequenceFeedbackAshAftermathNotifications)} " +
        $"world_consequence_feedback_suppressed_throttle={FormatNumber(State.WorldConsequenceFeedbackSuppressedThrottle)} " +
        $"world_consequence_feedback_presentation_failures={FormatNumber(State.WorldConsequenceFeedbackPresentationFailures)} " +
        $"world_consequence_feedback_log_only_fallbacks={FormatNumber(State.WorldConsequenceFeedbackLogOnlyFallbacks)} " +
        $"world_consequence_feedback_notification_sent={State.WorldConsequenceFeedbackNotificationSent.ToString().ToLowerInvariant()} " +
        $"world_consequence_feedback_notification_suppressed={State.WorldConsequenceFeedbackNotificationSuppressed.ToString().ToLowerInvariant()} " +
        $"world_consequence_feedback_primary_class={TimberbornLog.FormatToken(State.WorldConsequenceFeedbackPrimaryClass)} " +
        $"visual_field_surface_bound={State.VisualFieldSurfaceBound.ToString().ToLowerInvariant()} " +
        $"visual_field_surface_cells={FormatNumber(State.VisualFieldSurfaceCellCount)} " +
        $"visual_field_surface_updated_tick={FormatNumber(State.VisualFieldSurfaceLastUpdatedTick)} " +
        $"smoke_height_smoke_cells={FormatNumber(State.SmokeHeightSmokeCellCount)} " +
        $"smoke_height_ground_contact_smoke_cells={FormatNumber(State.SmokeHeightGroundContactSmokeCellCount)} " +
        $"smoke_height_absolute_ground_smoke_cells={FormatNumber(State.SmokeHeightAbsoluteGroundSmokeCellCount)} " +
        $"smoke_height_near_bottom_smoke_cells={FormatNumber(State.SmokeHeightNearBottomSmokeCellCount)} " +
        $"smoke_height_lowest_smoke_z={FormatNumber(State.SmokeHeightLowestSmokeZ)} " +
        $"smoke_height_highest_smoke_z={FormatNumber(State.SmokeHeightHighestSmokeZ)} " +
        $"smoke_height_peak_smoke={FormatNumber(State.SmokeHeightPeakSmoke)} " +
        $"smoke_height_smoke_cells_at_lowest_z={FormatNumber(State.SmokeHeightSmokeCellCountAtLowestZ)} " +
        $"smoke_height_contaminated_smoke_cells={FormatNumber(State.SmokeHeightContaminatedSmokeCellCount)} " +
        $"smoke_height_source_smoke_cells={FormatNumber(State.SmokeHeightSourceSmokeCellCount)} " +
        $"smoke_height_non_source_smoke_cells={FormatNumber(State.SmokeHeightNonSourceSmokeCellCount)} " +
        $"smoke_height_non_source_ground_contact_smoke_cells={FormatNumber(State.SmokeHeightNonSourceGroundContactSmokeCellCount)} " +
        $"smoke_height_max_non_source_smoke_distance_from_source={FormatNumber(State.SmokeHeightMaxNonSourceSmokeDistanceFromSource)} " +
        $"gpu_field_renderer_enabled={State.GpuFieldRendererEnabled.ToString().ToLowerInvariant()} " +
        $"gpu_field_renderer_material_ready={State.GpuFieldRendererMaterialReady.ToString().ToLowerInvariant()} " +
        $"gpu_field_renderer_surface_bound={State.GpuFieldRendererSurfaceBound.ToString().ToLowerInvariant()} " +
        $"gpu_field_renderer_visible_regions={FormatNumber(State.GpuFieldRendererVisibleRegionCount)} " +
        $"gpu_field_renderer_updated_regions={FormatNumber(State.GpuFieldRendererUpdatedRegionCount)} " +
        $"gpu_field_renderer_last_nonzero_updated_regions={FormatNumber(State.GpuFieldRendererLastNonZeroUpdatedRegionCount)} " +
        $"gpu_field_renderer_last_nonzero_updated_regions_tick={FormatNumber(State.GpuFieldRendererLastNonZeroUpdatedRegionTick)} " +
        $"gpu_field_renderer_max_updated_regions={FormatNumber(State.GpuFieldRendererMaxUpdatedRegionCount)} " +
        $"gpu_field_renderer_dropped_regions={FormatNumber(State.GpuFieldRendererDroppedRegionCount)} " +
        $"gpu_field_renderer_invisible_regions={FormatNumber(State.GpuFieldRendererInvisibleRegionCount)} " +
        $"gpu_field_renderer_material_failures={FormatNumber(State.GpuFieldRendererMaterialFailureCount)} " +
        $"gpu_field_renderer_updated_tick={FormatNumber(State.GpuFieldRendererLastUpdatedTick)} " +
        $"beaver_field_exposure_available={State.BeaverFieldExposureAvailable.ToString().ToLowerInvariant()} " +
        $"beaver_field_exposure_sampled_beavers={FormatNumber(State.BeaverFieldExposureSampledBeavers)} " +
        $"beaver_field_exposure_exposed_beavers={FormatNumber(State.BeaverFieldExposureExposedBeavers)} " +
        $"beaver_field_exposure_respiratory_cells={FormatNumber(State.BeaverFieldExposureRespiratoryCells)} " +
        $"beaver_field_exposure_burn_cells={FormatNumber(State.BeaverFieldExposureBurnCells)} " +
        $"beaver_field_exposure_contaminated_smoke_cells={FormatNumber(State.BeaverFieldExposureContaminatedSmokeCells)} " +
        $"beaver_field_exposure_toxic_cells={FormatNumber(State.BeaverFieldExposureToxicCells)} " +
        $"beaver_field_exposure_steam_cells={FormatNumber(State.BeaverFieldExposureSteamCells)} " +
        $"beaver_field_exposure_tainted_aftermath_cells={FormatNumber(State.BeaverFieldExposureTaintedAftermathCells)} " +
        $"beaver_field_exposure_skipped_no_position_api={FormatNumber(State.BeaverFieldExposureSkippedNoPositionApi)} " +
        $"beaver_field_exposure_skipped_bounded_sampling={FormatNumber(State.BeaverFieldExposureSkippedBoundedSampling)} " +
        $"beaver_field_exposure_unavailable_reason={TimberbornLog.FormatToken(State.BeaverFieldExposureUnavailableReason)} " +
        $"beaver_field_behavior_dispatcher_enabled={State.BeaverFieldBehaviorDispatcherEnabled.ToString().ToLowerInvariant()} " +
        $"beaver_field_behavior_tracked_beavers={FormatNumber(State.BeaverFieldBehaviorTrackedBeavers)} " +
        $"beaver_field_behavior_decisions_evaluated={FormatNumber(State.BeaverFieldBehaviorDecisionsEvaluated)} " +
        $"beaver_field_behavior_smoke_decisions_applied={FormatNumber(State.BeaverFieldBehaviorSmokeDecisionsApplied)} " +
        $"beaver_field_behavior_toxic_smoke_decisions_applied={FormatNumber(State.BeaverFieldBehaviorToxicSmokeDecisionsApplied)} " +
        $"beaver_field_behavior_fire_heat_decisions_applied={FormatNumber(State.BeaverFieldBehaviorFireHeatDecisionsApplied)} " +
        $"beaver_field_behavior_noop_decisions_applied={FormatNumber(State.BeaverFieldBehaviorNoOpDecisionsApplied)} " +
        $"beaver_field_behavior_decisions_skipped_cooldown={FormatNumber(State.BeaverFieldBehaviorDecisionsSkippedCooldown)} " +
        $"beaver_field_behavior_decisions_skipped_batch={FormatNumber(State.BeaverFieldBehaviorDecisionsSkippedBatch)} " +
        $"beaver_field_behavior_failed_decisions={FormatNumber(State.BeaverFieldBehaviorFailedDecisions)} " +
        $"beaver_field_behavior_unsupported_decisions={FormatNumber(State.BeaverFieldBehaviorUnsupportedDecisions)} " +
        $"beaver_field_behavior_recovery_actions={FormatNumber(State.BeaverFieldBehaviorRecoveryActions)} " +
        $"beaver_field_behavior_smoke_exposed_samples={FormatNumber(State.BeaverFieldBehaviorSmokeExposedSamples)} " +
        $"beaver_field_behavior_smoke_exposure_accumulated_samples={FormatNumber(State.BeaverFieldBehaviorSmokeExposureAccumulatedSamples)} " +
        $"beaver_field_behavior_smoke_coughing_entered={FormatNumber(State.BeaverFieldBehaviorSmokeCoughingEntered)} " +
        $"beaver_field_behavior_smoke_coughing_recovered={FormatNumber(State.BeaverFieldBehaviorSmokeCoughingRecovered)} " +
        $"beaver_field_behavior_smoke_coughing_slowdowns_applied={FormatNumber(State.BeaverFieldBehaviorSmokeCoughingSlowdownsApplied)} " +
        $"beaver_field_behavior_smoke_coughing_slowdowns_recovered={FormatNumber(State.BeaverFieldBehaviorSmokeCoughingSlowdownsRecovered)} " +
        $"beaver_field_behavior_smoke_recovery_decays={FormatNumber(State.BeaverFieldBehaviorSmokeRecoveryDecays)} " +
        $"beaver_field_behavior_smoke_choking_slowdowns_applied={FormatNumber(State.BeaverFieldBehaviorSmokeChokingSlowdownsApplied)} " +
        $"beaver_field_behavior_smoke_choking_slowdowns_recovered={FormatNumber(State.BeaverFieldBehaviorSmokeChokingSlowdownsRecovered)} " +
        $"beaver_field_behavior_toxic_smoke_exposed_beavers={FormatNumber(State.BeaverFieldBehaviorToxicSmokeExposedBeavers)} " +
        $"beaver_field_behavior_toxic_smoke_exposure_accumulated_samples={FormatNumber(State.BeaverFieldBehaviorToxicSmokeExposureAccumulatedSamples)} " +
        $"beaver_field_behavior_toxic_smoke_recovery_decays={FormatNumber(State.BeaverFieldBehaviorToxicSmokeRecoveryDecays)} " +
        $"beaver_field_behavior_fire_heat_exposed_beavers={FormatNumber(State.BeaverFieldBehaviorFireHeatExposedBeavers)} " +
        $"beaver_field_behavior_fire_heat_active_flame_contacts={FormatNumber(State.BeaverFieldBehaviorFireHeatActiveFlameContacts)} " +
        "beaver_field_behavior_fire_heat_contact_basis=nearby_visual_proxy " +
        $"beaver_field_behavior_fire_heat_recovery_decays={FormatNumber(State.BeaverFieldBehaviorFireHeatRecoveryDecays)} " +
        $"beaver_field_behavior_persistence_saves={FormatNumber(State.BeaverFieldBehaviorPersistenceSaves)} " +
        $"beaver_field_behavior_persistence_loads={FormatNumber(State.BeaverFieldBehaviorPersistenceLoads)} " +
        $"beaver_field_behavior_last_decision_tick={FormatNumber(State.BeaverFieldBehaviorLastDecisionTick)} " +
        $"burn_duration_proof_target={TimberbornLog.FormatToken(State.BurnDurationProofTarget)} " +
        $"burn_duration_proof_target_index={FormatNumber(State.BurnDurationProofTargetIndex)} " +
        $"burn_duration_proof_target_x={FormatNumber(State.BurnDurationProofTargetX)} " +
        $"burn_duration_proof_target_y={FormatNumber(State.BurnDurationProofTargetY)} " +
        $"burn_duration_proof_target_z={FormatNumber(State.BurnDurationProofTargetZ)} " +
        $"burn_duration_proof_initial_fuel={FormatNumber(State.BurnDurationProofInitialFuel)} " +
        $"burn_duration_proof_queued_tick={FormatNumber(State.BurnDurationProofQueuedTick)} " +
        $"burn_duration_proof_burn_start_tick={FormatNumber(State.BurnDurationProofBurnStartTick)} " +
        $"burn_duration_proof_depletion_tick={FormatNumber(State.BurnDurationProofDepletionTick)} " +
        $"burn_duration_proof_elapsed_burn_ticks={FormatNumber(State.BurnDurationProofElapsedBurnTicks)} " +
        $"burn_duration_proof_timeout_ticks={FormatNumber(State.BurnDurationProofTimeoutTicks)} " +
        $"burn_duration_proof_sustained_heat_ticks={FormatNumber(State.BurnDurationProofSustainedHeatTicks)} " +
        $"burn_duration_proof_sustained_heat_applied_ticks={FormatNumber(State.BurnDurationProofSustainedHeatAppliedTicks)} " +
        $"burn_duration_proof_sustained_heat_complete={State.BurnDurationProofSustainedHeatComplete.ToString().ToLowerInvariant()} " +
        $"burn_duration_proof_timed_out={State.BurnDurationProofTimedOut.ToString().ToLowerInvariant()} " +
        $"burn_duration_proof_status={TimberbornLog.FormatToken(State.BurnDurationProofStatus)} " +
        $"compatibility_probe_status={TimberbornLog.FormatToken(State.CompatibilityProbeStatus)} " +
        $"compatibility_probe_degraded={State.CompatibilityProbeDegraded.ToString().ToLowerInvariant()} " +
        $"compatibility_probe_required_passed={FormatNumber(State.CompatibilityProbeRequiredPassed)} " +
        $"compatibility_probe_required_total={FormatNumber(State.CompatibilityProbeRequiredTotal)} " +
        $"compatibility_probe_optional_passed={FormatNumber(State.CompatibilityProbeOptionalPassed)} " +
        $"compatibility_probe_optional_total={FormatNumber(State.CompatibilityProbeOptionalTotal)} " +
        $"compatibility_probe_degraded_features={TimberbornLog.FormatToken(State.CompatibilityProbeDegradedFeatures)} " +
        $"fire_sim_preset={TimberbornLog.FormatToken(State.FireSimPresetName)} " +
        $"fire_ignition_point={FormatNumber(State.FireSimPresetIgnitionPoint)} " +
        $"fire_water_ignition_penalty={FormatNumber(State.FireSimPresetWaterIgnitionPenalty)} " +
        $"fire_fuel_heat_weight={FormatNumber(State.FireSimPresetFuelHeatWeight)} " +
        $"fire_fuel_burn_down={FormatFraction(State.FireSimPresetFuelBurnDownNumerator, State.FireSimPresetFuelBurnDownDenominator)} " +
        $"sustained_ignition_dispatch_ticks={FormatNumber(State.SustainedIgnitionDispatchTicks)} " +
        $"world_import_total_sources={FormatNumber(State.WorldImportTotalSources)} " +
        $"world_import_terrain_sources={FormatNumber(State.WorldImportTerrainSources)} " +
        $"world_import_vegetation_sources={FormatNumber(State.WorldImportVegetationSources)} " +
        $"world_import_tree_sources={FormatNumber(State.WorldImportTreeSources)} " +
        $"world_import_crop_sources={FormatNumber(State.WorldImportCropSources)} " +
        $"world_import_building_sources={FormatNumber(State.WorldImportBuildingSources)} " +
        $"world_import_storage_sources={FormatNumber(State.WorldImportStorageSources)} " +
        $"world_import_infrastructure_sources={FormatNumber(State.WorldImportInfrastructureSources)} " +
        $"world_import_water_sources={FormatNumber(State.WorldImportWaterSources)} " +
        $"world_import_badwater_sources={FormatNumber(State.WorldImportBadwaterSources)} " +
        $"world_import_resolved_empty_cells={FormatNumber(State.WorldImportResolvedEmptyCells)} " +
        $"world_import_resolved_terrain_cells={FormatNumber(State.WorldImportResolvedTerrainCells)} " +
        $"world_import_resolved_vegetation_cells={FormatNumber(State.WorldImportResolvedVegetationCells)} " +
        $"world_import_resolved_tree_cells={FormatNumber(State.WorldImportResolvedTreeCells)} " +
        $"world_import_resolved_crop_cells={FormatNumber(State.WorldImportResolvedCropCells)} " +
        $"world_import_resolved_building_cells={FormatNumber(State.WorldImportResolvedBuildingCells)} " +
        $"world_import_resolved_storage_cells={FormatNumber(State.WorldImportResolvedStorageCells)} " +
        $"world_import_resolved_infrastructure_cells={FormatNumber(State.WorldImportResolvedInfrastructureCells)} " +
        $"world_import_resolved_water_cells={FormatNumber(State.WorldImportResolvedWaterCells)} " +
        $"world_import_resolved_badwater_cells={FormatNumber(State.WorldImportResolvedBadwaterCells)} " +
        $"persistent_restore_no_live_fuel_cells_cleared={FormatNumber(State.PersistentRestoreNoLiveFuelCellsCleared)} " +
        $"message={TimberbornLog.FormatToken(Message)}";

    public static TimberbornQaCommandResult CreateSuccess(
        string command,
        TimberbornQaCommandState state,
        IReadOnlyList<string> knownCommands,
        string message = "ok")
    {
        return new TimberbornQaCommandResult(command, true, "success", state, knownCommands, message);
    }

    public static TimberbornQaCommandResult CreateFailure(
        string command,
        string message,
        TimberbornQaCommandState state,
        IReadOnlyList<string> knownCommands)
    {
        return new TimberbornQaCommandResult(command, false, "failure", state, knownCommands, message);
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(uint? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatFraction(uint? numerator, uint? denominator)
    {
        return numerator.HasValue && denominator.HasValue
            ? $"{FormatNumber(numerator)}/{FormatNumber(denominator)}"
            : "placeholder";
    }

    private static string FormatFloat(float? value)
    {
        return value?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }
}
