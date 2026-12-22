namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornQaCommandBridge
{
    private TimberbornQaCommandResult ExecuteStatus()
    {
        return TimberbornQaCommandResult.CreateSuccess(StatusCommand, _stateProvider.GetState(), KnownCommands);
    }

    private TimberbornQaCommandResult ExecuteHelp()
    {
        string writableCommands = string.Join(
            ",",
            KnownCommands.Where(name => _commands[name].ChangesSimulator));
        string message = string.IsNullOrEmpty(writableCommands)
            ? $"Supported commands are read-only: {string.Join(", ", KnownCommands)}."
            : "Supported commands: " +
            $"{string.Join(",", KnownCommands)}. " +
            $"QA-only simulator change commands: {writableCommands}.";

        return TimberbornQaCommandResult.CreateSuccess(
            HelpCommand,
            _stateProvider.GetState(),
            KnownCommands,
            $"command_access={AccessMode}. {message}");
    }

    private TimberbornQaCommandResult ExecuteQaReadiness()
    {
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaReadinessCommand,
            state,
            KnownCommands,
            state.WildfireEnabled
                ? state.IsLoadedGameReady ? "loaded_game_ready" : "loaded_game_not_ready"
                : "wildfire_disabled");
    }

    private TimberbornQaCommandResult ExecuteQaSoilMoistureRange(
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe)
    {
        TimberbornQaSoilMoistureRangeResult range = soilMoistureMapProbe.ScanSoilMoistureRange();

        return TimberbornQaCommandResult.CreateSuccess(
            QaSoilMoistureRangeCommand,
            _stateProvider.GetState(),
            KnownCommands,
            "soil_moisture_range_" +
            $"samples={range.SampleCount}_" +
            $"skipped={range.SkippedCount}_" +
            $"moist_cells={range.MoistCellCount}_" +
            $"min={FormatFloat(range.Min)}_" +
            $"max={FormatFloat(range.Max)}_" +
            $"avg={FormatFloat(range.Average)}_" +
            $"min_x={range.MinX}_min_y={range.MinY}_min_z={range.MinZ}_" +
            $"max_x={range.MaxX}_max_y={range.MaxY}_max_z={range.MaxZ}");
    }

    private TimberbornQaCommandResult ExecuteQaAshCell(ITimberbornQaAshCellProbe ashCellProbe, string? argument)
    {
        TimberbornQaCommandState state = _stateProvider.GetState();
        if (!int.TryParse(argument, out int cellIndex) || cellIndex < 0)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshCellCommand,
                "Command 'qa-ash-cell' requires one non-negative cell index.",
                state,
                KnownCommands);
        }

        TimberbornQaAshCellProbeResult cell = ashCellProbe.InspectAshCell(cellIndex);

        return TimberbornQaCommandResult.CreateSuccess(
            QaAshCellCommand,
            state,
            KnownCommands,
            "ash_cell_" +
            $"cell_index={cell.CellIndex}_" +
            $"valid={cell.IsValid.ToString().ToLowerInvariant()}_" +
            $"x={FormatNumber(cell.X)}_" +
            $"y={FormatNumber(cell.Y)}_" +
            $"z={FormatNumber(cell.Z)}_" +
            $"packed_transport={FormatNumber(cell.PackedTransport)}_" +
            $"steam={FormatNumber(cell.Steam)}_" +
            $"smoke={FormatNumber(cell.Smoke)}_" +
            $"smoke_contamination={FormatNumber(cell.SmokeContamination)}_" +
            $"ash={FormatNumber(cell.Ash)}_" +
            $"ash_contamination={FormatNumber(cell.AshContamination)}_" +
            $"source={cell.Source.ToString().ToLowerInvariant()}_" +
            $"read_model_present={cell.ReadModelPresent.ToString().ToLowerInvariant()}_" +
            $"read_model_strength={FormatNumber(cell.ReadModelStrength)}_" +
            $"read_model_quality={TimberbornLog.FormatToken(cell.ReadModelQuality)}");
    }

    private TimberbornQaCommandResult ExecuteQaAdjustInventory(
        ITimberbornQaInventoryAdjuster inventoryAdjuster, string? profile)
    {
        if (profile is null || !TimberbornQaInventoryAdjustmentProfiles.IsKnown(profile))
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAdjustInventoryCommand,
                $"Command 'qa-adjust-inventory' requires one profile: {string.Join(", ", TimberbornQaInventoryAdjustmentProfiles.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaInventoryAdjustmentResult adjustmentResult =
            inventoryAdjuster.AdjustInventory(profile);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaAdjustInventoryCommand,
            state,
            KnownCommands,
            "adjusted_inventory_" +
            $"profile={adjustmentResult.Profile}_" +
            $"targets_scanned={adjustmentResult.TargetsScanned}_" +
            $"targets_adjusted={adjustmentResult.TargetsAdjusted}_" +
            $"explosives_added={adjustmentResult.ExplosivesAdded}_" +
            $"badwater_added={adjustmentResult.BadwaterAdded}_" +
            $"fertile_ash_added={adjustmentResult.FertileAshAdded}_" +
            $"logs_added={adjustmentResult.LogsAdded}");
    }

    private TimberbornQaCommandResult ExecuteQaDeltaStimulus(
        ITimberbornQaDeltaStimulus deltaStimulus, string? selector)
    {
        string targetSelector = selector ?? TimberbornQaFieldTargetSelectors.Default;
        TimberbornQaDeltaStimulusResult stimulusResult = deltaStimulus.QueueDeltaStimulus(targetSelector);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaDeltaStimulusCommand,
            state,
            KnownCommands,
            "queued_imported_field_stimulus_" +
            $"target_selector={stimulusResult.TargetSelector}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"set_ash={FormatNumber(stimulusResult.SetAsh)}_" +
            $"set_ash_contamination={FormatNumber(stimulusResult.SetAshContamination)}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}_" +
            $"queued_ash_changes={FormatNumber(stimulusResult.QueuedAshChangeCount)}_" +
            $"set_smoke={FormatNumber(stimulusResult.SetSmoke)}_" +
            $"set_smoke_contamination={FormatNumber(stimulusResult.SetSmokeContamination)}_" +
            $"queued_smoke_changes={FormatNumber(stimulusResult.QueuedSmokeChangeCount)}_" +
            $"burn_damage_target_key={TimberbornLog.FormatToken(stimulusResult.BurnDamageTargetKey)}_" +
            $"burn_damage_spec_id={TimberbornLog.FormatToken(stimulusResult.BurnDamageSpecId)}_" +
            $"burn_damage_target_kind={TimberbornLog.FormatToken(stimulusResult.BurnDamageTargetKind?.ToString())}_" +
            $"burn_damage_remaining_capacity={FormatNumber(stimulusResult.BurnDamageRemainingCapacity)}_" +
            $"burn_damage_probe_fuel={FormatNumber(stimulusResult.BurnDamageProbeFuel)}_" +
            $"burn_damage_spend_fuel={FormatNumber(stimulusResult.BurnDamageSpendFuel)}_" +
            $"direct_target_kind={TimberbornLog.FormatToken(stimulusResult.DirectTargetKind)}_" +
            $"direct_target_stable_id={TimberbornLog.FormatToken(stimulusResult.DirectTargetStableId)}_" +
            $"direct_target_scanned_cells={FormatNumber(stimulusResult.DirectTargetScannedCellCount)}_" +
            $"target_source={TimberbornLog.FormatToken(stimulusResult.TargetSource)}_" +
            $"registered_burn_damage_targets={FormatNumber(stimulusResult.RegisteredBurnDamageTargetCount)}_" +
            $"registered_crop_burn_targets={FormatNumber(stimulusResult.RegisteredCropBurnTargetCount)}_" +
            $"registered_crop_burn_owned_cells={FormatNumber(stimulusResult.RegisteredCropBurnOwnedCellCount)}_" +
            $"sustained_heat_set_cell={FormatNumber(stimulusResult.SustainedHeatSetCell)}_" +
            $"sustained_heat_requested_cycles={FormatNumber(stimulusResult.SustainedHeatRequestedCycleCount)}_" +
            $"sustained_heat_completed_cycles={FormatNumber(stimulusResult.SustainedHeatCompletedCycleCount)}_" +
            $"sustained_heat_remaining_cycles={FormatNumber(stimulusResult.SustainedHeatRemainingCycleCount)}_" +
            $"sustained_heat_queued_cycle={FormatNumber(stimulusResult.SustainedHeatQueuedCycleNumber)}_" +
            $"beaver_exposure_target_beaver_id={TimberbornLog.FormatToken(stimulusResult.BeaverExposureTargetBeaverId)}_" +
            $"beaver_exposure_target_beaver_x={FormatNumber(stimulusResult.BeaverExposureTargetBeaverX)}_" +
            $"beaver_exposure_target_beaver_y={FormatNumber(stimulusResult.BeaverExposureTargetBeaverY)}_" +
            $"beaver_exposure_target_beaver_z={FormatNumber(stimulusResult.BeaverExposureTargetBeaverZ)}_" +
            $"beaver_exposure_target_candidate_cells={FormatNumber(stimulusResult.BeaverExposureTargetCandidateCells)}_" +
            $"beaver_exposure_target_sampled_beavers={FormatNumber(stimulusResult.BeaverExposureTargetSampledBeavers)}_" +
            $"beaver_exposure_target_skipped_no_position_api={FormatNumber(stimulusResult.BeaverExposureTargetSkippedNoPositionApi)}_" +
            $"beaver_exposure_target_skipped_bounded_sampling={FormatNumber(stimulusResult.BeaverExposureTargetSkippedBoundedSampling)}");
    }

    private TimberbornQaCommandResult ExecuteQaStoredMaterialStimulus(
        ITimberbornQaStoredMaterialStimulus storedMaterialStimulus, string? target)
    {
        if (target is null || !TimberbornQaStoredMaterialStimulusTargets.IsKnown(target))
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaStoredMaterialStimulusCommand,
                $"Command 'qa-stored-material-stimulus' requires one target: {string.Join(", ", TimberbornQaStoredMaterialStimulusTargets.All)}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaStoredMaterialStimulusResult stimulusResult =
            storedMaterialStimulus.QueueStoredMaterialStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();
        TimberbornQaStoredMaterialStimulusQueuedTarget? primaryTarget = stimulusResult.Targets.FirstOrDefault();

        return TimberbornQaCommandResult.CreateSuccess(
            QaStoredMaterialStimulusCommand,
            state,
            KnownCommands,
            "queued_stored_material_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"target_count={stimulusResult.Targets.Count}_" +
            $"target_key={TimberbornLog.FormatToken(primaryTarget?.TargetKey)}_" +
            $"target_spec_id={TimberbornLog.FormatToken(primaryTarget?.TargetSpecId)}_" +
            $"target_good_id={TimberbornLog.FormatToken(primaryTarget?.GoodId)}_" +
            $"target_stock_before={FormatNumber(primaryTarget?.StockBefore)}_" +
            $"target_index={FormatNumber(primaryTarget?.CellIndex)}_" +
            $"target_x={FormatNumber(primaryTarget?.X)}_" +
            $"target_y={FormatNumber(primaryTarget?.Y)}_" +
            $"target_z={FormatNumber(primaryTarget?.Z)}_" +
            $"target_keys={TimberbornLog.FormatToken(string.Join("|", stimulusResult.Targets.Select(static item => item.TargetKey).Distinct(StringComparer.Ordinal)))}_" +
            $"target_good_ids={TimberbornLog.FormatToken(string.Join("|", stimulusResult.Targets.Select(static item => item.GoodId).Distinct(StringComparer.Ordinal)))}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaBuildingBurnoutStimulus(
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus)
    {
        TimberbornQaBuildingBurnoutStimulusResult stimulusResult =
            buildingBurnoutStimulus.QueueBuildingBurnoutStimulus();
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaBuildingBurnoutStimulusCommand,
            state,
            KnownCommands,
            "queued_building_burnout_stimulus_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"scanned_cells={stimulusResult.ScannedCellCount}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"set_fuel={stimulusResult.SetFuel}_" +
            $"queued_field_changes={stimulusResult.QueuedFieldChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaWaterSuppressionStimulus(
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus, string? selector)
    {
        string targetSelector = selector ?? TimberbornQaFieldTargetSelectors.Default;
        TimberbornQaWaterSuppressionStimulusResult stimulusResult =
            waterSuppressionStimulus.QueueWaterSuppressionStimulus(targetSelector);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaWaterSuppressionStimulusCommand,
            state,
            KnownCommands,
            "queued_water_suppression_stimulus_" +
            $"target_selector={stimulusResult.TargetSelector}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"target_soil_contamination={stimulusResult.TargetSoilContamination}_" +
            $"affected_cell_contaminated={stimulusResult.IsAffectedCellContaminated.ToString().ToLowerInvariant()}_" +
            $"contaminated_suppression_input={stimulusResult.IsContaminatedSuppressionInput.ToString().ToLowerInvariant()}_" +
            $"badwater_suppression_input={stimulusResult.IsBadwaterSuppressionInput.ToString().ToLowerInvariant()}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_water={stimulusResult.SetWater}_" +
            $"queued_water_changes={stimulusResult.QueuedWaterChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaAshWaterStimulus(
        ITimberbornQaAshWaterStimulus ashWaterStimulus, string? target)
    {
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaAshWaterStimulusCommand,
                "Command 'qa-ash-water-stimulus' requires one target: clean or tainted.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaAshWaterStimulusResult stimulusResult =
            ashWaterStimulus.QueueAshWaterStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaAshWaterStimulusCommand,
            state,
            KnownCommands,
            "queued_ash_water_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"ash_quality={stimulusResult.AshQuality}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"set_ash={stimulusResult.SetAsh}_" +
            $"set_ash_contamination={stimulusResult.SetAshContamination}_" +
            $"set_water={stimulusResult.SetWater}_" +
            $"queued_ash_changes={stimulusResult.QueuedAshChangeCount}_" +
            $"queued_water_changes={stimulusResult.QueuedWaterChangeCount}_" +
            $"expected_water_taint_attempts={stimulusResult.ExpectedWaterTaintAttemptCount}_" +
            $"expected_water_taint={stimulusResult.ExpectedWaterTaint.ToString().ToLowerInvariant()}");
    }

    private TimberbornQaCommandResult ExecuteQaBurnDurationStimulus(
        ITimberbornQaBurnDurationStimulus burnDurationStimulus, string? target)
    {
        if (target is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaBurnDurationStimulusCommand,
                "Command 'qa-burn-duration-stimulus' requires one target: low, medium, or high.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaBurnDurationStimulusResult stimulusResult =
            burnDurationStimulus.QueueBurnDurationStimulus(target);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaBurnDurationStimulusCommand,
            state,
            KnownCommands,
            "queued_burn_duration_stimulus_" +
            $"target={stimulusResult.Target}_" +
            $"target_index={stimulusResult.CellIndex}_" +
            $"target_x={stimulusResult.X}_" +
            $"target_y={stimulusResult.Y}_" +
            $"target_z={stimulusResult.Z}_" +
            $"target_material={stimulusResult.MaterialClass}_" +
            $"companion_target_id={stimulusResult.CompanionTargetId}_" +
            $"initial_cell={stimulusResult.InitialCell}_" +
            $"initial_fuel={stimulusResult.InitialFuel}_" +
            $"set_heat={stimulusResult.SetHeat}_" +
            $"timeout_ticks={stimulusResult.TimeoutTicks}_" +
            $"sustained_heat_ticks={stimulusResult.SustainedHeatTicks}_" +
            $"queued_heat_changes={stimulusResult.QueuedHeatChangeCount}");
    }

    private TimberbornQaCommandResult ExecuteQaFirePreset(
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector, string? presetName)
    {
        if (presetName is null)
        {
            return TimberbornQaCommandResult.CreateFailure(
                QaFirePresetCommand,
                $"Command 'qa-fire-preset' requires one preset: {string.Join(", ", TimberbornFireSimParameterPresets.All.Select(static preset => preset.Name))}.",
                _stateProvider.GetState(),
                KnownCommands);
        }

        TimberbornQaFireSimParameterPresetResult presetResult =
            fireSimParameterPresetSelector.SelectFireSimParameterPreset(presetName);
        TimberbornQaCommandState state = _stateProvider.GetState();

        return TimberbornQaCommandResult.CreateSuccess(
            QaFirePresetCommand,
            state,
            KnownCommands,
            "selected_fire_sim_preset_" +
            $"name={presetResult.Name}_" +
            $"ignition={presetResult.Parameters.IgnitionPoint}_" +
            $"water_ignition_penalty={presetResult.Parameters.FireWaterIgnitionPenalty}");
    }

    private static string FormatFloat(float? value)
    {
        return value?.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(byte? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(uint? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }
}
