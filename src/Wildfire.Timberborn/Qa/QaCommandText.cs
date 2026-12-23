namespace Wildfire.Timberborn.Qa;

// Stable single-line format read by the file client and archived player logs.
// Each field keeps its original spelling, position, units and missing-value convention.
internal static class QaCommandText
{
    internal static string Format(TimberbornQaCommandResult result)
    {
        var state = result.State;
        return
            "wildfire_command_result " +
            $"command={TimberbornLog.FormatToken(result.Command)} " +
            $"success={result.Success.ToString().ToLowerInvariant()} " +
            $"status={result.Status} " +
            "bridge_alive=true " +

            // Settlement and settings
            $"wildfire_enabled={state.WildfireEnabled.ToString().ToLowerInvariant()} " +
            $"visual_intensity_percent={state.VisualIntensityPercent} " +
            $"visual_debug_visibility={TimberbornLog.FormatToken(state.VisualDebugVisibility)} " +
            $"visual_debug_overlay_enabled={state.VisualDebugOverlayEnabled.ToString().ToLowerInvariant()} " +
            $"runtime_loaded={state.IsGameContextRuntimeLoaded.ToString().ToLowerInvariant()} " +
            $"loaded_game_ready={state.IsLoadedGameReady.ToString().ToLowerInvariant()} " +
            $"simulator_integrated={state.IsSimulatorIntegrated.ToString().ToLowerInvariant()} " +
            $"width={FormatNumber(state.Width)} " +
            $"height={FormatNumber(state.Height)} " +
            $"depth={FormatNumber(state.Depth)} " +
            $"tick_count={FormatNumber(state.TickCount)} " +
            $"queued_changes={FormatNumber(state.QueuedChangeCount)} " +
            $"last_delta_count={FormatNumber(state.LastDeltaCount)} " +

            // Dispatch and presentation
            $"last_delta_consumer_changed_cells={FormatNumber(state.LastDeltaConsumerChangedCellCount)} " +
            $"last_delta_consumer_debug_visual_updated_cells={FormatNumber(state.LastDeltaConsumerDebugVisualUpdatedCellCount)} " +
            $"last_delta_consumer_debug_visual_cells={FormatNumber(state.LastDeltaConsumerDebugVisualCellCount)} " +
            $"last_delta_consumer_started_burning={FormatNumber(state.LastDeltaConsumerStartedBurningCount)} " +
            $"last_delta_consumer_fuel_depleted={FormatNumber(state.LastDeltaConsumerFuelDepletedCount)} " +
            $"last_delta_consumer_water_changed={FormatNumber(state.LastDeltaConsumerWaterChangedCount)} " +
            $"last_positive_water_changed_tick={FormatNumber(state.LastPositiveWaterChangedTick)} " +
            $"last_positive_water_changed_count={FormatNumber(state.LastPositiveWaterChangedCount)} " +
            $"last_delta_consumer_visual_effect_events={FormatNumber(state.LastDeltaConsumerVisualEffectEventCount)} " +
            $"last_delta_consumer_visual_effect_failures={FormatNumber(state.LastDeltaConsumerVisualEffectFailureCount)} " +
            $"last_delta_consumer_gameplay_consequences={FormatNumber(state.LastDeltaConsumerGameplayConsequenceCount)} " +
            $"last_delta_consumer_building_burnout_considered_deltas={FormatNumber(state.LastDeltaConsumerBuildingBurnoutConsideredDeltaCount)} " +
            $"last_delta_consumer_building_burnout_matched_cells={FormatNumber(state.LastDeltaConsumerBuildingBurnoutMatchedCellCount)} " +
            $"last_delta_consumer_building_burnout_applied_consequences={FormatNumber(state.LastDeltaConsumerBuildingBurnoutAppliedConsequenceCount)} " +

            // Damage registrations
            $"burn_damage_registered_targets={FormatNumber(state.BurnDamageRegisteredTargetCount)} " +
            $"burn_damage_registered_owned_cells={FormatNumber(state.BurnDamageRegisteredOwnedCellCount)} " +
            $"burn_damage_registered_unknown_specs={FormatNumber(state.BurnDamageRegisteredUnknownSpecCount)} " +
            $"burn_damage_registered_missing_resources={FormatNumber(state.BurnDamageRegisteredMissingResourceCount)} " +
            $"burn_damage_registered_total_capacity={FormatNumber(state.BurnDamageRegisteredTotalCapacity)} " +
            $"burn_damage_registered_zero_capacity_targets={FormatNumber(state.BurnDamageRegisteredZeroCapacityTargetCount)} " +
            $"burn_damage_registered_crop_burn_targets={FormatNumber(state.BurnDamageRegisteredCropBurnTargetCount)} " +
            $"burn_damage_registered_crop_burn_owned_cells={FormatNumber(state.BurnDamageRegisteredCropBurnOwnedCellCount)} " +
            $"burn_damage_registered_tree_burn_targets={FormatNumber(state.BurnDamageRegisteredTreeBurnTargetCount)} " +
            $"burn_damage_registered_tree_burn_owned_cells={FormatNumber(state.BurnDamageRegisteredTreeBurnOwnedCellCount)} " +

            // Stimulus and selection
            $"qa_delta_stimulus_target_index={FormatNumber(state.QaDeltaStimulusTargetCellIndex)} " +
            $"qa_delta_stimulus_target_x={FormatNumber(state.QaDeltaStimulusTargetX)} " +
            $"qa_delta_stimulus_target_y={FormatNumber(state.QaDeltaStimulusTargetY)} " +
            $"qa_delta_stimulus_target_z={FormatNumber(state.QaDeltaStimulusTargetZ)} " +
            $"qa_delta_stimulus_target_source={TimberbornLog.FormatToken(state.QaDeltaStimulusTargetSource)} " +
            $"qa_delta_stimulus_sustained_heat_set_cell={FormatNumber(state.QaDeltaStimulusSustainedHeatSetCell)} " +
            $"qa_delta_stimulus_sustained_heat_requested_cycles={FormatNumber(state.QaDeltaStimulusSustainedHeatRequestedCycleCount)} " +
            $"qa_delta_stimulus_sustained_heat_completed_cycles={FormatNumber(state.QaDeltaStimulusSustainedHeatCompletedCycleCount)} " +
            $"qa_delta_stimulus_sustained_heat_remaining_cycles={FormatNumber(state.QaDeltaStimulusSustainedHeatRemainingCycleCount)} " +
            $"qa_delta_stimulus_sustained_heat_queued_cycle={FormatNumber(state.QaDeltaStimulusSustainedHeatQueuedCycleNumber)} " +
            $"qa_delta_stimulus_sustained_heat_last_completed_tick={FormatNumber(state.QaDeltaStimulusSustainedHeatLastCompletedTick)} " +
            $"qa_delta_stimulus_sustained_heat_active={state.QaDeltaStimulusSustainedHeatActive.ToString().ToLowerInvariant()} " +
            $"selected_crop_target_state={TimberbornLog.FormatToken(state.SelectedCropTargetSelectionState)} " +
            $"selected_crop_target_object_type={TimberbornLog.FormatToken(state.SelectedCropTargetObjectType)} " +
            $"selected_crop_target_object_name={TimberbornLog.FormatToken(state.SelectedCropTargetObjectName)} " +
            $"selected_crop_target_block_object={TimberbornLog.FormatToken(state.SelectedCropTargetBlockObjectName)} " +
            $"selected_crop_target_component_count={FormatNumber(state.SelectedCropTargetComponentCount)} " +
            $"selected_crop_target_components={TimberbornLog.FormatToken(state.SelectedCropTargetComponentTypes)} " +
            $"selected_crop_target_occupied_cells={FormatNumber(state.SelectedCropTargetOccupiedCellCount)} " +
            $"selected_crop_target_occupied_in_grid_cells={FormatNumber(state.SelectedCropTargetOccupiedInGridCellCount)} " +
            $"selected_crop_target_yield_debug={TimberbornLog.FormatToken(state.SelectedCropTargetYieldDebug)} " +
            $"selected_crop_target_failure={TimberbornLog.FormatToken(state.SelectedCropTargetFailureReason)} " +

            // Plants and buildings
            $"last_delta_consumer_crop_burn_considered_targets={FormatNumber(state.LastDeltaConsumerCropBurnConsideredTargetCount)} " +
            $"last_delta_consumer_crop_burn_burnable_targets={FormatNumber(state.LastDeltaConsumerCropBurnBurnableTargetCount)} " +
            $"last_delta_consumer_crop_burn_yield_lost={FormatNumber(state.LastDeltaConsumerCropBurnYieldLost)} " +
            $"last_delta_consumer_crop_burn_killed_crops={FormatNumber(state.LastDeltaConsumerCropBurnKilledCropCount)} " +
            $"last_delta_consumer_crop_burn_visual_state_updates={FormatNumber(state.LastDeltaConsumerCropBurnVisualStateUpdateCount)} " +
            $"last_delta_consumer_crop_burn_coalesced_cells={FormatNumber(state.LastDeltaConsumerCropBurnCoalescedCellCount)} " +
            $"last_delta_consumer_crop_burn_unmapped_targets={FormatNumber(state.LastDeltaConsumerCropBurnUnmappedTargetCount)} " +
            $"last_delta_consumer_crop_burn_unknown_harvest_resources={FormatNumber(state.LastDeltaConsumerCropBurnUnknownHarvestResourceCount)} " +
            $"last_delta_consumer_crop_burn_non_burnable_targets={FormatNumber(state.LastDeltaConsumerCropBurnNonBurnableTargetCount)} " +
            $"last_delta_consumer_tree_burn_considered_targets={FormatNumber(state.LastDeltaConsumerTreeBurnConsideredTargetCount)} " +
            $"last_delta_consumer_tree_burn_burnable_targets={FormatNumber(state.LastDeltaConsumerTreeBurnBurnableTargetCount)} " +
            $"last_delta_consumer_tree_burn_yield_lost={FormatNumber(state.LastDeltaConsumerTreeBurnYieldLost)} " +
            $"last_delta_consumer_tree_burn_killed_trees={FormatNumber(state.LastDeltaConsumerTreeBurnKilledTreeCount)} " +
            $"last_delta_consumer_tree_burn_visual_state_updates={FormatNumber(state.LastDeltaConsumerTreeBurnVisualStateUpdateCount)} " +
            $"last_delta_consumer_tree_burn_coalesced_cells={FormatNumber(state.LastDeltaConsumerTreeBurnCoalescedCellCount)} " +
            $"last_delta_consumer_tree_burn_unmapped_targets={FormatNumber(state.LastDeltaConsumerTreeBurnUnmappedTargetCount)} " +
            $"last_delta_consumer_tree_burn_unknown_cuttable_resources={FormatNumber(state.LastDeltaConsumerTreeBurnUnknownCuttableResourceCount)} " +
            $"last_delta_consumer_tree_burn_non_burnable_targets={FormatNumber(state.LastDeltaConsumerTreeBurnNonBurnableTargetCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_considered_deltas={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackConsideredDeltaCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_matched_structure_cells={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackMatchedStructureCellCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_duplicate_structure_targets_suppressed={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackDuplicateStructureTargetSuppressedCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_zero_burnable_capacity_targets={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackZeroBurnableCapacityTargetCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_material_value_lost={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackMaterialValueLost)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_closed_structures={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackClosedStructureCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_repair_blocked={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackRepairBlockedCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_repair_eligible={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackRepairEligibleCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_stage_scorched={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackScorchedStageCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_stage_partial_construction={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackPartialConstructionStageCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_stage_unfinished={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackUnfinishedStageCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_visual_applied={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackVisualRollbackAppliedCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_construction_phase_entered={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackConstructionPhaseEnteredCount)} " +
            $"last_delta_consumer_structure_burn_damage_rollback_total_damage_applied={FormatNumber(state.LastDeltaConsumerStructureBurnDamageRollbackTotalDamageApplied)} " +
            $"last_delta_consumer_burn_damage_considered_cells={FormatNumber(state.LastDeltaConsumerBurnDamageConsideredCellCount)} " +
            $"last_delta_consumer_burn_damage_candidate_cells={FormatNumber(state.LastDeltaConsumerBurnDamageDamageCandidateCellCount)} " +
            $"last_delta_consumer_burn_damage_resolved_target_cells={FormatNumber(state.LastDeltaConsumerBurnDamageResolvedTargetCellCount)} " +
            $"last_delta_consumer_burn_damage_unresolved_cells={FormatNumber(state.LastDeltaConsumerBurnDamageUnresolvedCellCount)} " +
            $"last_delta_consumer_burn_damage_duplicate_cells_suppressed={FormatNumber(state.LastDeltaConsumerBurnDamageDuplicateCellSuppressedCount)} " +
            $"last_delta_consumer_burn_damage_applied_targets={FormatNumber(state.LastDeltaConsumerBurnDamageAppliedTargetCount)} " +
            $"last_delta_consumer_burn_damage_total_damage_applied={FormatNumber(state.LastDeltaConsumerBurnDamageTotalDamageApplied)} " +
            $"last_delta_consumer_burn_damage_persistence_writes={FormatNumber(state.LastDeltaConsumerBurnDamagePersistenceWriteCount)} " +
            $"last_positive_building_burnout_applied_tick={FormatNumber(state.LastPositiveBuildingBurnoutAppliedTick)} " +
            $"last_positive_building_burnout_applied_count={FormatNumber(state.LastPositiveBuildingBurnoutAppliedCount)} " +
            $"last_positive_burn_damage_applied_tick={FormatNumber(state.LastPositiveBurnDamageAppliedTick)} " +
            $"last_positive_burn_damage_applied_targets={FormatNumber(state.LastPositiveBurnDamageAppliedTargetCount)} " +
            $"last_positive_burn_damage_total_damage_applied={FormatNumber(state.LastPositiveBurnDamageTotalDamageApplied)} " +
            $"last_positive_structure_burn_damage_rollback_tick={FormatNumber(state.LastPositiveStructureBurnDamageRollbackTick)} " +
            $"last_positive_structure_burn_damage_rollback_stage_unfinished={FormatNumber(state.LastPositiveStructureBurnDamageRollbackUnfinishedStageCount)} " +
            $"last_positive_structure_burn_damage_rollback_construction_phase_entered={FormatNumber(state.LastPositiveStructureBurnDamageRollbackConstructionPhaseEnteredCount)} " +
            $"last_positive_structure_burn_damage_rollback_total_damage_applied={FormatNumber(state.LastPositiveStructureBurnDamageRollbackTotalDamageApplied)} " +

            // Goods and infrastructure
            $"last_delta_consumer_stored_good_burn_considered_deltas={FormatNumber(state.LastDeltaConsumerStoredGoodBurnConsideredDeltaCount)} " +
            $"last_delta_consumer_stored_good_burn_matched_storage_cells={FormatNumber(state.LastDeltaConsumerStoredGoodBurnMatchedStorageCellCount)} " +
            $"last_delta_consumer_stored_good_burn_duplicate_storage_targets_suppressed={FormatNumber(state.LastDeltaConsumerStoredGoodBurnDuplicateStorageTargetSuppressedCount)} " +
            $"last_delta_consumer_stored_good_burnable_stacks={FormatNumber(state.LastDeltaConsumerStoredGoodBurnableStackCount)} " +
            $"last_delta_consumer_stored_good_burn_destroyed_items={FormatNumber(state.LastDeltaConsumerStoredGoodBurnDestroyedItemCount)} " +
            $"last_delta_consumer_stored_good_burn_hazardous_goods={FormatNumber(state.LastDeltaConsumerStoredGoodBurnHazardousGoodCount)} " +
            $"last_delta_consumer_stored_good_burn_unknown_resources={FormatNumber(state.LastDeltaConsumerStoredGoodBurnUnknownResourceCount)} " +
            $"last_delta_consumer_stored_good_burn_skipped_non_burnable_items={FormatNumber(state.LastDeltaConsumerStoredGoodBurnSkippedNonBurnableItemCount)} " +
            $"last_delta_consumer_explosive_infrastructure_considered_deltas={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureConsideredDeltaCount)} " +
            $"last_delta_consumer_explosive_infrastructure_matched_target_cells={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureMatchedTargetCellCount)} " +
            $"last_delta_consumer_explosive_infrastructure_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_explosive_infrastructure_armed_targets={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureArmedTargetCount)} " +
            $"last_delta_consumer_explosive_infrastructure_triggered_targets={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureTriggeredTargetCount)} " +
            $"last_delta_consumer_explosive_infrastructure_native_triggered_targets={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureNativeTriggeredTargetCount)} " +
            $"last_delta_consumer_explosive_infrastructure_heat_pulse_cells={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureHeatPulseCellCount)} " +
            $"last_delta_consumer_explosive_infrastructure_skipped_setting_disabled={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureSkippedSettingDisabledCount)} " +
            $"last_delta_consumer_explosive_infrastructure_skipped_already_triggered={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureSkippedAlreadyTriggeredCount)} " +
            $"last_delta_consumer_explosive_infrastructure_last_triggered_depth={FormatNumber(state.LastDeltaConsumerExplosiveInfrastructureLastTriggeredDepth)} " +
            $"last_delta_consumer_detonator_fire_safety_considered_deltas={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyConsideredDeltaCount)} " +
            $"last_delta_consumer_detonator_fire_safety_matched_target_cells={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyMatchedTargetCellCount)} " +
            $"last_delta_consumer_detonator_fire_safety_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_detonator_fire_safety_disabled_targets={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyDisabledTargetCount)} " +
            $"last_delta_consumer_detonator_fire_safety_armed_targets={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyArmedTargetCount)} " +
            $"last_delta_consumer_detonator_fire_safety_skipped_setting_disabled={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetySkippedSettingDisabledCount)} " +
            $"last_delta_consumer_detonator_fire_safety_recoverability_preserved={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyRecoverabilityPreservedCount)} " +
            $"last_delta_consumer_detonator_fire_safety_recoverability_unknown={FormatNumber(state.LastDeltaConsumerDetonatorFireSafetyRecoverabilityUnknownCount)} " +
            $"last_delta_consumer_tunnel_fire_considered_deltas={FormatNumber(state.LastDeltaConsumerTunnelFireConsideredDeltaCount)} " +
            $"last_delta_consumer_tunnel_fire_matched_target_cells={FormatNumber(state.LastDeltaConsumerTunnelFireMatchedTargetCellCount)} " +
            $"last_delta_consumer_tunnel_fire_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerTunnelFireDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_tunnel_fire_unstable_targets={FormatNumber(state.LastDeltaConsumerTunnelFireUnstableTargetCount)} " +
            $"last_delta_consumer_tunnel_fire_native_explode_attempted={FormatNumber(state.LastDeltaConsumerTunnelFireNativeExplodeAttemptedCount)} " +
            $"last_delta_consumer_tunnel_fire_native_explode_applied={FormatNumber(state.LastDeltaConsumerTunnelFireNativeExplodeAppliedCount)} " +
            $"last_delta_consumer_tunnel_fire_destruction_deferred={FormatNumber(state.LastDeltaConsumerTunnelFireDestructionDeferredCount)} " +
            $"last_delta_consumer_tunnel_fire_skipped_setting_disabled={FormatNumber(state.LastDeltaConsumerTunnelFireSkippedSettingDisabledCount)} " +
            $"last_delta_consumer_tunnel_fire_recoverability_preserved={FormatNumber(state.LastDeltaConsumerTunnelFireRecoverabilityPreservedCount)} " +
            $"last_delta_consumer_tunnel_fire_recoverability_unknown={FormatNumber(state.LastDeltaConsumerTunnelFireRecoverabilityUnknownCount)} " +
            $"last_delta_consumer_path_infrastructure_considered_deltas={FormatNumber(state.LastDeltaConsumerPathInfrastructureConsideredDeltaCount)} " +
            $"last_delta_consumer_path_infrastructure_matched_target_cells={FormatNumber(state.LastDeltaConsumerPathInfrastructureMatchedTargetCellCount)} " +
            $"last_delta_consumer_path_infrastructure_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerPathInfrastructureDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_path_infrastructure_zero_cost_targets={FormatNumber(state.LastDeltaConsumerPathInfrastructureZeroCostTargetCount)} " +
            $"last_delta_consumer_path_infrastructure_damaged_targets={FormatNumber(state.LastDeltaConsumerPathInfrastructureDamagedTargetCount)} " +
            $"last_delta_consumer_path_infrastructure_blocked_targets={FormatNumber(state.LastDeltaConsumerPathInfrastructureBlockedTargetCount)} " +
            $"last_delta_consumer_path_infrastructure_repair_eligible_targets={FormatNumber(state.LastDeltaConsumerPathInfrastructureRepairEligibleTargetCount)} " +
            $"last_delta_consumer_path_infrastructure_total_damage_applied={FormatNumber(state.LastDeltaConsumerPathInfrastructureTotalDamageApplied)} " +
            $"last_delta_consumer_power_infrastructure_considered_deltas={FormatNumber(state.LastDeltaConsumerPowerInfrastructureConsideredDeltaCount)} " +
            $"last_delta_consumer_power_infrastructure_matched_target_cells={FormatNumber(state.LastDeltaConsumerPowerInfrastructureMatchedTargetCellCount)} " +
            $"last_delta_consumer_power_infrastructure_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerPowerInfrastructureDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_power_infrastructure_metal_only_noop_targets={FormatNumber(state.LastDeltaConsumerPowerInfrastructureMetalOnlyNoOpTargetCount)} " +
            $"last_delta_consumer_power_infrastructure_damaged_targets={FormatNumber(state.LastDeltaConsumerPowerInfrastructureDamagedTargetCount)} " +
            $"last_delta_consumer_power_infrastructure_disabled_or_disconnected_targets={FormatNumber(state.LastDeltaConsumerPowerInfrastructureDisabledOrDisconnectedTargetCount)} " +
            $"last_delta_consumer_power_infrastructure_repair_eligible_targets={FormatNumber(state.LastDeltaConsumerPowerInfrastructureRepairEligibleTargetCount)} " +
            $"last_delta_consumer_power_infrastructure_total_damage_applied={FormatNumber(state.LastDeltaConsumerPowerInfrastructureTotalDamageApplied)} " +
            $"last_delta_consumer_water_infrastructure_considered_deltas={FormatNumber(state.LastDeltaConsumerWaterInfrastructureConsideredDeltaCount)} " +
            $"last_delta_consumer_water_infrastructure_matched_target_cells={FormatNumber(state.LastDeltaConsumerWaterInfrastructureMatchedTargetCellCount)} " +
            $"last_delta_consumer_water_infrastructure_duplicate_targets_suppressed={FormatNumber(state.LastDeltaConsumerWaterInfrastructureDuplicateTargetSuppressedCount)} " +
            $"last_delta_consumer_water_infrastructure_inert_material_noop_targets={FormatNumber(state.LastDeltaConsumerWaterInfrastructureInertMaterialNoOpTargetCount)} " +
            $"last_delta_consumer_water_infrastructure_difficult_to_burn_noop_targets={FormatNumber(state.LastDeltaConsumerWaterInfrastructureDifficultToBurnNoOpTargetCount)} " +
            $"last_delta_consumer_water_infrastructure_burnable_material_value={FormatNumber(state.LastDeltaConsumerWaterInfrastructureBurnableMaterialValue)} " +
            $"last_delta_consumer_water_infrastructure_damaged_targets={FormatNumber(state.LastDeltaConsumerWaterInfrastructureDamagedTargetCount)} " +
            $"last_delta_consumer_water_infrastructure_water_state_mutation_attempts={FormatNumber(state.LastDeltaConsumerWaterInfrastructureWaterStateMutationAttemptCount)} " +
            $"last_delta_consumer_water_infrastructure_repair_eligible_targets={FormatNumber(state.LastDeltaConsumerWaterInfrastructureRepairEligibleTargetCount)} " +
            $"last_delta_consumer_water_infrastructure_total_damage_applied={FormatNumber(state.LastDeltaConsumerWaterInfrastructureTotalDamageApplied)} " +

            // Ash and contamination
            $"ash_field_entries={FormatNumber(state.AshFieldEntries)} " +
            $"ash_field_fertile_cells={FormatNumber(state.AshFieldFertileCells)} " +
            $"ash_field_spent_cells={FormatNumber(state.AshFieldSpentCells)} " +
            $"ash_field_tainted_cells={FormatNumber(state.AshFieldTaintedCells)} " +
            $"ash_field_contaminated_burn_sources={FormatNumber(state.AshFieldContaminatedBurnSources)} " +
            $"ash_field_contaminated_affected_cells={FormatNumber(state.AshFieldContaminatedAffectedCells)} " +
            $"ash_field_growth_candidate_cells={FormatNumber(state.AshFieldGrowthCandidateCells)} " +
            $"ash_field_growth_applied_growables={FormatNumber(state.AshFieldGrowthAppliedGrowables)} " +
            $"ash_field_growth_skipped_tainted_cells={FormatNumber(state.AshFieldGrowthSkippedTaintedCells)} " +
            $"contamination_fire_contaminated_burn_sources={FormatNumber(state.ContaminationFireContaminatedBurnSources)} " +
            $"contamination_fire_contaminated_affected_cells={FormatNumber(state.ContaminationFireContaminatedAffectedCells)} " +
            $"contamination_fire_contaminated_affected_map_cells={FormatNumber(state.ContaminationFireContaminatedAffectedMapCells)} " +
            $"contamination_fire_badwater_water_like_map_cells={FormatNumber(state.ContaminationFireBadwaterWaterLikeMapCells)} " +
            $"contamination_fire_contaminated_water_like_map_cells={FormatNumber(state.ContaminationFireContaminatedWaterLikeMapCells)} " +
            $"contamination_fire_badwater_suppression_inputs={FormatNumber(state.ContaminationFireBadwaterSuppressionInputs)} " +
            $"contamination_fire_contaminated_water_suppression_inputs={FormatNumber(state.ContaminationFireContaminatedWaterSuppressionInputs)} " +
            $"contamination_fire_toxic_smoke_cells={FormatNumber(state.ContaminationFireToxicSmokeCells)} " +
            $"contamination_fire_native_decontamination_attempts={FormatNumber(state.ContaminationFireNativeDecontaminationAttempts)} " +
            $"tainted_ash_poison_candidate_cells={FormatNumber(state.TaintedAshPoisonCandidateCells)} " +
            $"tainted_ash_poison_applied_cells={FormatNumber(state.TaintedAshPoisonAppliedCells)} " +
            $"tainted_ash_poison_outcome={state.TaintedAshPoisonOutcome ?? "unknown"} " +
            $"ash_water_washout_candidate_ash_cells={FormatNumber(state.AshWaterWashoutCandidateAshCells)} " +
            $"ash_water_washout_clean_ash_washed={FormatNumber(state.AshWaterWashoutCleanAshWashed)} " +
            $"ash_water_washout_tainted_ash_washed={FormatNumber(state.AshWaterWashoutTaintedAshWashed)} " +
            $"ash_water_washout_water_taint_attempts={FormatNumber(state.AshWaterWashoutWaterTaintAttempts)} " +
            $"ash_water_washout_water_taint_successes={FormatNumber(state.AshWaterWashoutWaterTaintSuccesses)} " +
            $"ash_water_washout_no_op_cells={FormatNumber(state.AshWaterWashoutNoOpCells)} " +
            $"fertile_ash_gatherer_posts={FormatNumber(state.FertileAshGathererPosts)} " +
            $"fertile_ash_collection_candidate_cells={FormatNumber(state.FertileAshCollectionCandidateCells)} " +
            $"fertile_ash_collection_reachable_cells={FormatNumber(state.FertileAshCollectionReachableCells)} " +
            $"fertile_ash_collected_goods={FormatNumber(state.FertileAshCollectedGoods)} " +
            $"fertile_ash_collection_depleted_cells={FormatNumber(state.FertileAshCollectionDepletedCells)} " +
            $"fertile_ash_collection_skipped_tainted_or_spent_cells={FormatNumber(state.FertileAshCollectionSkippedTaintedOrSpentCells)} " +

            // Notifications
            $"last_delta_consumer_alerts={FormatNumber(state.LastDeltaConsumerAlertCount)} " +
            $"last_player_fire_alert_tick={FormatNumber(state.LastPlayerFireAlertTick)} " +
            $"last_player_fire_alert_started_fires={FormatNumber(state.LastPlayerFireAlertStartedFireCount)} " +
            $"last_player_fire_alert_fuel_spent={FormatNumber(state.LastPlayerFireAlertFuelSpentCount)} " +
            $"last_player_fire_alert_max_heat={FormatNumber(state.LastPlayerFireAlertMaxHeat)} " +
            $"player_fire_alert_notifications={FormatNumber(state.PlayerFireAlertNotificationCount)} " +
            $"player_fire_alert_presentation_failures={FormatNumber(state.PlayerFireAlertPresentationFailureCount)} " +
            $"player_fire_alert_notification_sent={state.PlayerFireAlertNotificationSent.ToString().ToLowerInvariant()} " +
            $"last_player_fire_alert_message={TimberbornLog.FormatToken(state.LastPlayerFireAlertMessage)} " +
            $"world_consequence_feedback_source_events={FormatNumber(state.WorldConsequenceFeedbackSourceEvents)} " +
            $"world_consequence_feedback_coalesced_events={FormatNumber(state.WorldConsequenceFeedbackCoalescedEvents)} " +
            $"world_consequence_feedback_active_fire_events={FormatNumber(state.WorldConsequenceFeedbackActiveFireEvents)} " +
            $"structure_on_fire_events_received={FormatNumber(state.StructureOnFireEventsReceived)} " +
            $"structure_on_fire_events_coalesced={FormatNumber(state.StructureOnFireEventsCoalesced)} " +
            $"structure_on_fire_notifications_sent={FormatNumber(state.StructureOnFireNotificationsSent)} " +
            $"structure_on_fire_notifications_throttled={FormatNumber(state.StructureOnFireNotificationsThrottled)} " +
            $"structure_on_fire_presentation_failures={FormatNumber(state.StructureOnFirePresentationFailures)} " +
            $"world_consequence_feedback_structure_on_fire_events={FormatNumber(state.WorldConsequenceFeedbackStructureOnFireEvents)} " +
            $"world_consequence_feedback_building_damage_closure_events={FormatNumber(state.WorldConsequenceFeedbackBuildingDamageClosureEvents)} " +
            $"world_consequence_feedback_plant_crop_resource_loss_events={FormatNumber(state.WorldConsequenceFeedbackPlantCropResourceLossEvents)} " +
            $"world_consequence_feedback_beaver_danger_death_events={FormatNumber(state.WorldConsequenceFeedbackBeaverDangerDeathEvents)} " +
            $"world_consequence_feedback_ash_aftermath_events={FormatNumber(state.WorldConsequenceFeedbackAshAftermathEvents)} " +
            $"world_consequence_feedback_notifications={FormatNumber(state.WorldConsequenceFeedbackNotifications)} " +
            $"world_consequence_feedback_active_fire_notifications={FormatNumber(state.WorldConsequenceFeedbackActiveFireNotifications)} " +
            $"world_consequence_feedback_structure_on_fire_notifications={FormatNumber(state.WorldConsequenceFeedbackStructureOnFireNotifications)} " +
            $"world_consequence_feedback_building_damage_closure_notifications={FormatNumber(state.WorldConsequenceFeedbackBuildingDamageClosureNotifications)} " +
            $"world_consequence_feedback_plant_crop_resource_loss_notifications={FormatNumber(state.WorldConsequenceFeedbackPlantCropResourceLossNotifications)} " +
            $"world_consequence_feedback_beaver_danger_death_notifications={FormatNumber(state.WorldConsequenceFeedbackBeaverDangerDeathNotifications)} " +
            $"world_consequence_feedback_ash_aftermath_notifications={FormatNumber(state.WorldConsequenceFeedbackAshAftermathNotifications)} " +
            $"world_consequence_feedback_suppressed_throttle={FormatNumber(state.WorldConsequenceFeedbackSuppressedThrottle)} " +
            $"world_consequence_feedback_presentation_failures={FormatNumber(state.WorldConsequenceFeedbackPresentationFailures)} " +
            $"world_consequence_feedback_log_only_fallbacks={FormatNumber(state.WorldConsequenceFeedbackLogOnlyFallbacks)} " +
            $"world_consequence_feedback_notification_sent={state.WorldConsequenceFeedbackNotificationSent.ToString().ToLowerInvariant()} " +
            $"world_consequence_feedback_notification_suppressed={state.WorldConsequenceFeedbackNotificationSuppressed.ToString().ToLowerInvariant()} " +
            $"world_consequence_feedback_primary_class={TimberbornLog.FormatToken(state.WorldConsequenceFeedbackPrimaryClass)} " +

            // Rendering
            $"visual_field_surface_bound={state.VisualFieldSurfaceBound.ToString().ToLowerInvariant()} " +
            $"visual_field_surface_cells={FormatNumber(state.VisualFieldSurfaceCellCount)} " +
            $"visual_field_surface_updated_tick={FormatNumber(state.VisualFieldSurfaceLastUpdatedTick)} " +
            $"smoke_height_smoke_cells={FormatNumber(state.SmokeHeightSmokeCellCount)} " +
            $"smoke_height_ground_contact_smoke_cells={FormatNumber(state.SmokeHeightGroundContactSmokeCellCount)} " +
            $"smoke_height_absolute_ground_smoke_cells={FormatNumber(state.SmokeHeightAbsoluteGroundSmokeCellCount)} " +
            $"smoke_height_near_bottom_smoke_cells={FormatNumber(state.SmokeHeightNearBottomSmokeCellCount)} " +
            $"smoke_height_lowest_smoke_z={FormatNumber(state.SmokeHeightLowestSmokeZ)} " +
            $"smoke_height_highest_smoke_z={FormatNumber(state.SmokeHeightHighestSmokeZ)} " +
            $"smoke_height_peak_smoke={FormatNumber(state.SmokeHeightPeakSmoke)} " +
            $"smoke_height_smoke_cells_at_lowest_z={FormatNumber(state.SmokeHeightSmokeCellCountAtLowestZ)} " +
            $"smoke_height_contaminated_smoke_cells={FormatNumber(state.SmokeHeightContaminatedSmokeCellCount)} " +
            $"smoke_height_source_smoke_cells={FormatNumber(state.SmokeHeightSourceSmokeCellCount)} " +
            $"smoke_height_non_source_smoke_cells={FormatNumber(state.SmokeHeightNonSourceSmokeCellCount)} " +
            $"smoke_height_non_source_ground_contact_smoke_cells={FormatNumber(state.SmokeHeightNonSourceGroundContactSmokeCellCount)} " +
            $"smoke_height_max_non_source_smoke_distance_from_source={FormatNumber(state.SmokeHeightMaxNonSourceSmokeDistanceFromSource)} " +
            $"gpu_field_renderer_enabled={state.GpuFieldRendererEnabled.ToString().ToLowerInvariant()} " +
            $"gpu_field_renderer_material_ready={state.GpuFieldRendererMaterialReady.ToString().ToLowerInvariant()} " +
            $"gpu_field_renderer_surface_bound={state.GpuFieldRendererSurfaceBound.ToString().ToLowerInvariant()} " +
            $"gpu_field_renderer_visible_regions={FormatNumber(state.GpuFieldRendererVisibleRegionCount)} " +
            $"gpu_field_renderer_updated_regions={FormatNumber(state.GpuFieldRendererUpdatedRegionCount)} " +
            $"gpu_field_renderer_last_nonzero_updated_regions={FormatNumber(state.GpuFieldRendererLastNonZeroUpdatedRegionCount)} " +
            $"gpu_field_renderer_last_nonzero_updated_regions_tick={FormatNumber(state.GpuFieldRendererLastNonZeroUpdatedRegionTick)} " +
            $"gpu_field_renderer_max_updated_regions={FormatNumber(state.GpuFieldRendererMaxUpdatedRegionCount)} " +
            $"gpu_field_renderer_dropped_regions={FormatNumber(state.GpuFieldRendererDroppedRegionCount)} " +
            $"gpu_field_renderer_invisible_regions={FormatNumber(state.GpuFieldRendererInvisibleRegionCount)} " +
            $"gpu_field_renderer_material_failures={FormatNumber(state.GpuFieldRendererMaterialFailureCount)} " +
            $"gpu_field_renderer_updated_tick={FormatNumber(state.GpuFieldRendererLastUpdatedTick)} " +

            // Exposure and behavior
            $"beaver_field_exposure_available={state.BeaverFieldExposureAvailable.ToString().ToLowerInvariant()} " +
            $"beaver_field_exposure_sampled_beavers={FormatNumber(state.BeaverFieldExposureSampledBeavers)} " +
            $"beaver_field_exposure_exposed_beavers={FormatNumber(state.BeaverFieldExposureExposedBeavers)} " +
            $"beaver_field_exposure_respiratory_cells={FormatNumber(state.BeaverFieldExposureRespiratoryCells)} " +
            $"beaver_field_exposure_burn_cells={FormatNumber(state.BeaverFieldExposureBurnCells)} " +
            $"beaver_field_exposure_contaminated_smoke_cells={FormatNumber(state.BeaverFieldExposureContaminatedSmokeCells)} " +
            $"beaver_field_exposure_toxic_cells={FormatNumber(state.BeaverFieldExposureToxicCells)} " +
            $"beaver_field_exposure_steam_cells={FormatNumber(state.BeaverFieldExposureSteamCells)} " +
            $"beaver_field_exposure_tainted_aftermath_cells={FormatNumber(state.BeaverFieldExposureTaintedAftermathCells)} " +
            $"beaver_field_exposure_skipped_no_position_api={FormatNumber(state.BeaverFieldExposureSkippedNoPositionApi)} " +
            $"beaver_field_exposure_skipped_bounded_sampling={FormatNumber(state.BeaverFieldExposureSkippedBoundedSampling)} " +
            $"beaver_field_exposure_unavailable_reason={TimberbornLog.FormatToken(state.BeaverFieldExposureUnavailableReason)} " +
            $"beaver_field_behavior_dispatcher_enabled={state.BeaverFieldBehaviorDispatcherEnabled.ToString().ToLowerInvariant()} " +
            $"beaver_field_behavior_tracked_beavers={FormatNumber(state.BeaverFieldBehaviorTrackedBeavers)} " +
            $"beaver_field_behavior_decisions_evaluated={FormatNumber(state.BeaverFieldBehaviorDecisionsEvaluated)} " +
            $"beaver_field_behavior_smoke_decisions_applied={FormatNumber(state.BeaverFieldBehaviorSmokeDecisionsApplied)} " +
            $"beaver_field_behavior_toxic_smoke_decisions_applied={FormatNumber(state.BeaverFieldBehaviorToxicSmokeDecisionsApplied)} " +
            $"beaver_field_behavior_fire_heat_decisions_applied={FormatNumber(state.BeaverFieldBehaviorFireHeatDecisionsApplied)} " +
            $"beaver_field_behavior_noop_decisions_applied={FormatNumber(state.BeaverFieldBehaviorNoOpDecisionsApplied)} " +
            $"beaver_field_behavior_decisions_skipped_cooldown={FormatNumber(state.BeaverFieldBehaviorDecisionsSkippedCooldown)} " +
            $"beaver_field_behavior_decisions_skipped_batch={FormatNumber(state.BeaverFieldBehaviorDecisionsSkippedBatch)} " +
            $"beaver_field_behavior_failed_decisions={FormatNumber(state.BeaverFieldBehaviorFailedDecisions)} " +
            $"beaver_field_behavior_unsupported_decisions={FormatNumber(state.BeaverFieldBehaviorUnsupportedDecisions)} " +
            $"beaver_field_behavior_recovery_actions={FormatNumber(state.BeaverFieldBehaviorRecoveryActions)} " +
            $"beaver_field_behavior_smoke_exposed_samples={FormatNumber(state.BeaverFieldBehaviorSmokeExposedSamples)} " +
            $"beaver_field_behavior_smoke_exposure_accumulated_samples={FormatNumber(state.BeaverFieldBehaviorSmokeExposureAccumulatedSamples)} " +
            $"beaver_field_behavior_smoke_coughing_entered={FormatNumber(state.BeaverFieldBehaviorSmokeCoughingEntered)} " +
            $"beaver_field_behavior_smoke_coughing_recovered={FormatNumber(state.BeaverFieldBehaviorSmokeCoughingRecovered)} " +
            $"beaver_field_behavior_smoke_coughing_slowdowns_applied={FormatNumber(state.BeaverFieldBehaviorSmokeCoughingSlowdownsApplied)} " +
            $"beaver_field_behavior_smoke_coughing_slowdowns_recovered={FormatNumber(state.BeaverFieldBehaviorSmokeCoughingSlowdownsRecovered)} " +
            $"beaver_field_behavior_smoke_recovery_decays={FormatNumber(state.BeaverFieldBehaviorSmokeRecoveryDecays)} " +
            $"beaver_field_behavior_smoke_choking_slowdowns_applied={FormatNumber(state.BeaverFieldBehaviorSmokeChokingSlowdownsApplied)} " +
            $"beaver_field_behavior_smoke_choking_slowdowns_recovered={FormatNumber(state.BeaverFieldBehaviorSmokeChokingSlowdownsRecovered)} " +
            $"beaver_field_behavior_toxic_smoke_exposed_beavers={FormatNumber(state.BeaverFieldBehaviorToxicSmokeExposedBeavers)} " +
            $"beaver_field_behavior_toxic_smoke_exposure_accumulated_samples={FormatNumber(state.BeaverFieldBehaviorToxicSmokeExposureAccumulatedSamples)} " +
            $"beaver_field_behavior_toxic_smoke_recovery_decays={FormatNumber(state.BeaverFieldBehaviorToxicSmokeRecoveryDecays)} " +
            $"beaver_field_behavior_fire_heat_exposed_beavers={FormatNumber(state.BeaverFieldBehaviorFireHeatExposedBeavers)} " +
            $"beaver_field_behavior_fire_heat_active_flame_contacts={FormatNumber(state.BeaverFieldBehaviorFireHeatActiveFlameContacts)} " +
            "beaver_field_behavior_fire_heat_contact_basis=nearby_visual_proxy " +
            $"beaver_field_behavior_fire_heat_recovery_decays={FormatNumber(state.BeaverFieldBehaviorFireHeatRecoveryDecays)} " +
            $"beaver_field_behavior_persistence_saves={FormatNumber(state.BeaverFieldBehaviorPersistenceSaves)} " +
            $"beaver_field_behavior_persistence_loads={FormatNumber(state.BeaverFieldBehaviorPersistenceLoads)} " +
            $"beaver_field_behavior_last_decision_tick={FormatNumber(state.BeaverFieldBehaviorLastDecisionTick)} " +

            // Burn duration
            $"burn_duration_proof_target={TimberbornLog.FormatToken(state.BurnDurationProofTarget)} " +
            $"burn_duration_proof_target_index={FormatNumber(state.BurnDurationProofTargetIndex)} " +
            $"burn_duration_proof_target_x={FormatNumber(state.BurnDurationProofTargetX)} " +
            $"burn_duration_proof_target_y={FormatNumber(state.BurnDurationProofTargetY)} " +
            $"burn_duration_proof_target_z={FormatNumber(state.BurnDurationProofTargetZ)} " +
            $"burn_duration_proof_initial_fuel={FormatNumber(state.BurnDurationProofInitialFuel)} " +
            $"burn_duration_proof_queued_tick={FormatNumber(state.BurnDurationProofQueuedTick)} " +
            $"burn_duration_proof_burn_start_tick={FormatNumber(state.BurnDurationProofBurnStartTick)} " +
            $"burn_duration_proof_depletion_tick={FormatNumber(state.BurnDurationProofDepletionTick)} " +
            $"burn_duration_proof_elapsed_burn_ticks={FormatNumber(state.BurnDurationProofElapsedBurnTicks)} " +
            $"burn_duration_proof_timeout_ticks={FormatNumber(state.BurnDurationProofTimeoutTicks)} " +
            $"burn_duration_proof_sustained_heat_ticks={FormatNumber(state.BurnDurationProofSustainedHeatTicks)} " +
            $"burn_duration_proof_sustained_heat_applied_ticks={FormatNumber(state.BurnDurationProofSustainedHeatAppliedTicks)} " +
            $"burn_duration_proof_sustained_heat_complete={state.BurnDurationProofSustainedHeatComplete.ToString().ToLowerInvariant()} " +
            $"burn_duration_proof_timed_out={state.BurnDurationProofTimedOut.ToString().ToLowerInvariant()} " +
            $"burn_duration_proof_status={TimberbornLog.FormatToken(state.BurnDurationProofStatus)} " +

            // Compatibility and presets
            $"compatibility_probe_status={TimberbornLog.FormatToken(state.CompatibilityProbeStatus)} " +
            $"compatibility_probe_degraded={state.CompatibilityProbeDegraded.ToString().ToLowerInvariant()} " +
            $"compatibility_probe_required_passed={FormatNumber(state.CompatibilityProbeRequiredPassed)} " +
            $"compatibility_probe_required_total={FormatNumber(state.CompatibilityProbeRequiredTotal)} " +
            $"compatibility_probe_optional_passed={FormatNumber(state.CompatibilityProbeOptionalPassed)} " +
            $"compatibility_probe_optional_total={FormatNumber(state.CompatibilityProbeOptionalTotal)} " +
            $"compatibility_probe_degraded_features={TimberbornLog.FormatToken(state.CompatibilityProbeDegradedFeatures)} " +
            $"fire_sim_preset={TimberbornLog.FormatToken(state.FireSimPresetName)} " +
            $"fire_ignition_point={FormatNumber(state.FireSimPresetIgnitionPoint)} " +
            $"fire_water_ignition_penalty={FormatNumber(state.FireSimPresetWaterIgnitionPenalty)} " +
            $"fire_fuel_heat_weight={FormatNumber(state.FireSimPresetFuelHeatWeight)} " +
            $"fire_fuel_burn_down={FormatFraction(state.FireSimPresetFuelBurnDownNumerator, state.FireSimPresetFuelBurnDownDenominator)} " +
            $"sustained_ignition_dispatch_ticks={FormatNumber(state.SustainedIgnitionDispatchTicks)} " +

            // World import and restore
            $"world_import_total_sources={FormatNumber(state.WorldImportTotalSources)} " +
            $"world_import_terrain_sources={FormatNumber(state.WorldImportTerrainSources)} " +
            $"world_import_vegetation_sources={FormatNumber(state.WorldImportVegetationSources)} " +
            $"world_import_tree_sources={FormatNumber(state.WorldImportTreeSources)} " +
            $"world_import_crop_sources={FormatNumber(state.WorldImportCropSources)} " +
            $"world_import_building_sources={FormatNumber(state.WorldImportBuildingSources)} " +
            $"world_import_storage_sources={FormatNumber(state.WorldImportStorageSources)} " +
            $"world_import_infrastructure_sources={FormatNumber(state.WorldImportInfrastructureSources)} " +
            $"world_import_water_sources={FormatNumber(state.WorldImportWaterSources)} " +
            $"world_import_badwater_sources={FormatNumber(state.WorldImportBadwaterSources)} " +
            $"world_import_resolved_empty_cells={FormatNumber(state.WorldImportResolvedEmptyCells)} " +
            $"world_import_resolved_terrain_cells={FormatNumber(state.WorldImportResolvedTerrainCells)} " +
            $"world_import_resolved_vegetation_cells={FormatNumber(state.WorldImportResolvedVegetationCells)} " +
            $"world_import_resolved_tree_cells={FormatNumber(state.WorldImportResolvedTreeCells)} " +
            $"world_import_resolved_crop_cells={FormatNumber(state.WorldImportResolvedCropCells)} " +
            $"world_import_resolved_building_cells={FormatNumber(state.WorldImportResolvedBuildingCells)} " +
            $"world_import_resolved_storage_cells={FormatNumber(state.WorldImportResolvedStorageCells)} " +
            $"world_import_resolved_infrastructure_cells={FormatNumber(state.WorldImportResolvedInfrastructureCells)} " +
            $"world_import_resolved_water_cells={FormatNumber(state.WorldImportResolvedWaterCells)} " +
            $"world_import_resolved_badwater_cells={FormatNumber(state.WorldImportResolvedBadwaterCells)} " +
            $"persistent_restore_no_live_fuel_cells_cleared={FormatNumber(state.PersistentRestoreNoLiveFuelCellsCleared)} " +
            $"message={TimberbornLog.FormatToken(result.Message)}";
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
