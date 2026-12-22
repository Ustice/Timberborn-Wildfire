using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// Resolve the live simulation and bindings at command time. A world can
// still be waiting for initialization when the file bridge starts.
public sealed class TimberbornQaRuntimeCommands :
    ITimberbornQaDeltaStimulus,
    ITimberbornQaBuildingBurnoutStimulus,
    ITimberbornQaWaterSuppressionStimulus,
    ITimberbornQaAshWaterStimulus,
    ITimberbornQaBurnDurationStimulus,
    ITimberbornQaFireSimParameterPresetSelector,
    ITimberbornQaInventoryAdjuster,
    ITimberbornQaStoredMaterialStimulus
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornPlayerFireAlertCameraFocus _playerFireAlertCameraFocus;
    private readonly TimberbornFireSimParameterPresetState _fireSimParameterPresetState;
    private readonly TimberbornSelectedTreeTargetProvider _selectedTreeTargetProvider;
    private readonly TimberbornSelectedCropTargetProvider _selectedCropTargetProvider;
    private readonly ITimberbornFireLogSink _logSink = new UnityTimberbornFireLogSink();

    public TimberbornQaRuntimeCommands(TimberbornFireRuntime runtime, EntitySelectionService selection,
        EntityRegistry entities, TimberbornPlayerFireAlertCameraFocus camera, TimberbornFireSimParameterPresetState presets)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _entityRegistry = entities;
        _playerFireAlertCameraFocus = camera;
        _fireSimParameterPresetState = presets;
        _selectedTreeTargetProvider = new(selection);
        _selectedCropTargetProvider = new(selection);
    }

    internal TimberbornQaCommandBridge CreateBridge(
        ITimberbornQaSoilMoistureMapProbe soil, ITimberbornQaCommandLogSink log,
        TimberbornQaCommandAccess access, ITimberbornQaBorrowedDuty borrowedDuty, ITimberbornQaSession session)
    {
        var diagnostics = new TimberbornQaRuntimeDiagnostics(_runtime, _selectedCropTargetProvider);
        return new TimberbornQaCommandBridge(
            stateProvider: diagnostics,
            deltaStimulus: this,
            buildingBurnoutStimulus: this,
            waterSuppressionStimulus: this,
            burnDurationStimulus: this,
            fireSimParameterPresetSelector: this,
            soilMoistureMapProbe: soil,
            logSink: log,
            ashCellProbe: diagnostics,
            ashWaterStimulus: this,
            inventoryAdjuster: this,
            storedMaterialStimulus: this,
            access: access,
            borrowedDuty: borrowedDuty,
            session: session);
    }

    public TimberbornQaDeltaStimulusResult QueueDeltaStimulus(string targetSelector)
    {
        var fire = _runtime.RequireFireSystem();
        var bindings = _runtime.Bindings;
        string normalizedSelector = TimberbornQaFieldTargetSelectors.Normalize(targetSelector);
        TimberbornBeaverFieldExposureQaTarget? beaverExposureTarget =
            normalizedSelector is TimberbornQaFieldTargetSelectors.BeaverExposure or
                TimberbornQaFieldTargetSelectors.ToxicBeaverExposure
                ? _runtime.Exposure.SelectQaStimulusTarget(fire.RequireInitializedGrid())
                : null;
        TimberbornQaDeltaStimulusResult result = normalizedSelector == TimberbornQaFieldTargetSelectors.SelectedTree
            ? fire.Qa.QueueQaSelectedTreeDeltaStimulus(_selectedTreeTargetProvider)
            : fire.Qa.QueueQaDeltaStimulus(
                normalizedSelector,
                bindings?.BurnDamageService?.States,
                bindings?.ExplosiveInfrastructure,
                bindings?.DetonatorSafety,
                bindings?.TunnelFire,
                normalizedSelector is TimberbornQaFieldTargetSelectors.Default or
                    TimberbornQaFieldTargetSelectors.Crop or
                    TimberbornQaFieldTargetSelectors.Bush
                    ? FindOrRegisterSelectedCropTarget(fire.RequireInitializedGrid())
                    : null,
                beaverExposureTarget);
        if (normalizedSelector == TimberbornQaFieldTargetSelectors.ContaminatedTree)
        {
            _playerFireAlertCameraFocus.FocusCell(result.CellIndex);
        }

        _logSink.Info(
            "wildfire_timberborn_qa_delta_stimulus_queued " +
            $"target_selector={result.TargetSelector} " +
            $"cell_index={result.CellIndex} " +
            $"x={result.X} " +
            $"y={result.Y} " +
            $"z={result.Z} " +
            $"target_material={result.MaterialClass} " +
            $"companion_target_id={result.CompanionTargetId} " +
            $"initial_cell={result.InitialCell} " +
            $"set_heat={result.SetHeat} " +
            $"queued_heat_changes={result.QueuedHeatChangeCount} " +
            $"set_smoke={FormatNumber(result.SetSmoke)} " +
            $"set_smoke_contamination={FormatNumber(result.SetSmokeContamination)} " +
            $"queued_smoke_changes={FormatNumber(result.QueuedSmokeChangeCount)} " +
            $"burn_damage_target_key={TimberbornQaCommandBridge.FormatToken(result.BurnDamageTargetKey)} " +
            $"burn_damage_spec_id={TimberbornQaCommandBridge.FormatToken(result.BurnDamageSpecId)} " +
            $"burn_damage_target_kind={TimberbornQaCommandBridge.FormatToken(result.BurnDamageTargetKind?.ToString())} " +
            $"burn_damage_remaining_capacity={FormatNumber(result.BurnDamageRemainingCapacity)} " +
            $"burn_damage_probe_fuel={FormatNumber(result.BurnDamageProbeFuel)} " +
            $"burn_damage_spend_fuel={FormatNumber(result.BurnDamageSpendFuel)} " +
            $"direct_target_kind={TimberbornQaCommandBridge.FormatToken(result.DirectTargetKind)} " +
            $"direct_target_stable_id={TimberbornQaCommandBridge.FormatToken(result.DirectTargetStableId)} " +
            $"direct_target_scanned_cells={FormatNumber(result.DirectTargetScannedCellCount)} " +
            $"target_source={TimberbornQaCommandBridge.FormatToken(result.TargetSource)} " +
            $"registered_burn_damage_targets={FormatNumber(result.RegisteredBurnDamageTargetCount)} " +
            $"registered_crop_burn_targets={FormatNumber(result.RegisteredCropBurnTargetCount)} " +
            $"registered_crop_burn_owned_cells={FormatNumber(result.RegisteredCropBurnOwnedCellCount)} " +
            $"sustained_heat_requested_cycles={FormatNumber(result.SustainedHeatRequestedCycleCount)} " +
            $"sustained_heat_completed_cycles={FormatNumber(result.SustainedHeatCompletedCycleCount)} " +
            $"sustained_heat_remaining_cycles={FormatNumber(result.SustainedHeatRemainingCycleCount)} " +
            $"sustained_heat_queued_cycle={FormatNumber(result.SustainedHeatQueuedCycleNumber)} " +
            $"beaver_exposure_target_beaver_id={TimberbornQaCommandBridge.FormatToken(result.BeaverExposureTargetBeaverId)} " +
            $"beaver_exposure_target_beaver_x={FormatNumber(result.BeaverExposureTargetBeaverX)} " +
            $"beaver_exposure_target_beaver_y={FormatNumber(result.BeaverExposureTargetBeaverY)} " +
            $"beaver_exposure_target_beaver_z={FormatNumber(result.BeaverExposureTargetBeaverZ)} " +
            $"beaver_exposure_target_candidate_cells={FormatNumber(result.BeaverExposureTargetCandidateCells)} " +
            $"beaver_exposure_target_sampled_beavers={FormatNumber(result.BeaverExposureTargetSampledBeavers)} " +
            $"beaver_exposure_target_skipped_no_position_api={FormatNumber(result.BeaverExposureTargetSkippedNoPositionApi)} " +
            $"beaver_exposure_target_skipped_bounded_sampling={FormatNumber(result.BeaverExposureTargetSkippedBoundedSampling)}");

        return result;
    }

    private TimberbornQaSelectedCropTarget? FindOrRegisterSelectedCropTarget(FireGrid grid)
    {
        if (_runtime.Bindings?.BurnDamageService is not { } burnDamageService)
        {
            return null;
        }

        try
        {
            return _selectedCropTargetProvider.FindSelectedTarget(grid, burnDamageService.States);
        }
        catch (InvalidOperationException) when (burnDamageService.States.Count == 0)
        {
            TimberbornLiveCropBurnDamageTargets selectedTargets =
                _selectedCropTargetProvider.CollectSelectedTargets(grid);
            if (selectedTargets.Registrations.Count == 0)
            {
                throw;
            }

            TimberbornBurnDamageRegistrationSummary registrationSummary = burnDamageService.RegisterTargets(
                grid,
                selectedTargets.Registrations,
                selectedTargets.Descriptors);
            _logSink.Info(
                "wildfire_timberborn_selected_crop_target_registered " +
                $"targets={registrationSummary.TargetCount} " +
                $"owned_cells={registrationSummary.OwnedCellCount}");

            return _selectedCropTargetProvider.FindSelectedTarget(grid, burnDamageService.States);
        }
    }

    public TimberbornQaBuildingBurnoutStimulusResult QueueBuildingBurnoutStimulus()
    {
        ITimberbornQaBuildingBurnoutStimulusTargetProvider targetProvider =
            _runtime.Bindings?.BuildingBurnoutStimulus ??
            throw new InvalidOperationException(
                "QA building burnout stimulus requires a Timberborn pausable building target provider.");
        TimberbornQaBuildingBurnoutStimulusResult result =
            _runtime.RequireFireSystem().Qa.QueueBuildingBurnoutQaStimulus(targetProvider);
        _logSink.Info(
            "wildfire_timberborn_qa_building_burnout_stimulus_queued " +
            $"cell_index={result.CellIndex} " +
            $"x={result.X} " +
            $"y={result.Y} " +
            $"z={result.Z} " +
            $"scanned_cells={result.ScannedCellCount} " +
            $"set_heat={result.SetHeat} " +
            $"set_fuel={result.SetFuel} " +
            $"queued_field_changes={result.QueuedFieldChangeCount}");

        return result;
    }

    public TimberbornQaWaterSuppressionStimulusResult QueueWaterSuppressionStimulus(string targetSelector)
    {
        TimberbornQaWaterSuppressionStimulusResult result =
            _runtime.RequireFireSystem().Qa.QueueWaterSuppressionQaStimulus(targetSelector);
        _logSink.Info(
            "wildfire_timberborn_qa_water_suppression_queued " +
            $"target_selector={result.TargetSelector} " +
            $"cell_index={result.CellIndex} " +
            $"x={result.X} " +
            $"y={result.Y} " +
            $"z={result.Z} " +
            $"target_material={result.MaterialClass} " +
            $"companion_target_id={result.CompanionTargetId} " +
            $"target_soil_contamination={result.TargetSoilContamination} " +
            $"affected_cell_contaminated={result.IsAffectedCellContaminated.ToString().ToLowerInvariant()} " +
            $"contaminated_suppression_input={result.IsContaminatedSuppressionInput.ToString().ToLowerInvariant()} " +
            $"badwater_suppression_input={result.IsBadwaterSuppressionInput.ToString().ToLowerInvariant()} " +
            $"initial_cell={result.InitialCell} " +
            $"set_water={result.SetWater} " +
            $"queued_water_changes={result.QueuedWaterChangeCount}");

        return result;
    }

    public TimberbornQaAshWaterStimulusResult QueueAshWaterStimulus(string target)
    {
        TimberbornQaAshWaterStimulusResult result =
            _runtime.RequireFireSystem().Qa.QueueAshWaterQaStimulus(target);
        _logSink.Info(
            "wildfire_timberborn_qa_ash_water_stimulus_queued " +
            $"target={result.Target} " +
            $"ash_quality={result.AshQuality} " +
            $"cell_index={result.CellIndex} " +
            $"x={result.X} " +
            $"y={result.Y} " +
            $"z={result.Z} " +
            $"target_material={result.MaterialClass} " +
            $"companion_target_id={result.CompanionTargetId} " +
            $"initial_cell={result.InitialCell} " +
            $"set_ash={result.SetAsh} " +
            $"set_ash_contamination={result.SetAshContamination} " +
            $"set_water={result.SetWater} " +
            $"queued_ash_changes={result.QueuedAshChangeCount} " +
            $"queued_water_changes={result.QueuedWaterChangeCount} " +
            $"expected_water_taint_attempts={result.ExpectedWaterTaintAttemptCount}");

        return result;
    }

    public TimberbornQaBurnDurationStimulusResult QueueBurnDurationStimulus(string target)
    {
        TimberbornQaBurnDurationStimulusResult result =
            _runtime.RequireFireSystem().Qa.QueueBurnDurationQaStimulus(target);
        _logSink.Info(
            "wildfire_timberborn_qa_burn_duration_stimulus_queued " +
            $"target={result.Target} " +
            $"cell_index={result.CellIndex} " +
            $"x={result.X} " +
            $"y={result.Y} " +
            $"z={result.Z} " +
            $"target_material={result.MaterialClass} " +
            $"companion_target_id={result.CompanionTargetId} " +
            $"initial_cell={result.InitialCell} " +
            $"initial_fuel={result.InitialFuel} " +
            $"set_heat={result.SetHeat} " +
            $"timeout_ticks={result.TimeoutTicks} " +
            $"sustained_heat_ticks={result.SustainedHeatTicks} " +
            $"queued_heat_changes={result.QueuedHeatChangeCount}");

        return result;
    }

    public TimberbornQaFireSimParameterPresetResult SelectFireSimParameterPreset(string presetName)
    {
        TimberbornQaFireSimParameterPresetResult result =
            _fireSimParameterPresetState.SelectFireSimParameterPreset(presetName);
        _logSink.Info(
            "wildfire_timberborn_fire_sim_preset_selected " +
            $"preset={TimberbornQaCommandBridge.FormatToken(result.Name)} " +
            $"ignition={result.Parameters.IgnitionPoint} " +
            $"water_ignition_penalty={result.Parameters.FireWaterIgnitionPenalty}");
        if (_runtime.FireSystem is { } fireSystem)
        {
            bool applied = fireSystem.TryApplyPreset(_fireSimParameterPresetState.CurrentPreset);
            _logSink.Info(
                "wildfire_timberborn_fire_sim_preset_live_update " +
                $"preset={TimberbornQaCommandBridge.FormatToken(result.Name)} " +
                $"applied={applied.ToString().ToLowerInvariant()}");
        }

        return result;
    }

    public TimberbornQaInventoryAdjustmentResult AdjustInventory(string profile)
    {
        if (_runtime.Bindings?.InventoryAdjuster is not { } inventoryAdjuster)
        {
            throw new InvalidOperationException(
                "QA inventory adjustment is unavailable until the Timberborn fire runtime is initialized.");
        }

        TimberbornQaInventoryAdjustmentResult result = inventoryAdjuster.AdjustInventory(profile);
        _logSink.Info(
            "wildfire_timberborn_qa_inventory_adjusted " +
            $"profile={TimberbornQaCommandBridge.FormatToken(result.Profile)} " +
            $"targets_scanned={result.TargetsScanned} " +
            $"targets_adjusted={result.TargetsAdjusted} " +
            $"explosives_added={result.ExplosivesAdded} " +
            $"badwater_added={result.BadwaterAdded} " +
            $"fertile_ash_added={result.FertileAshAdded} " +
            $"logs_added={result.LogsAdded}");

        return result;
    }

    public TimberbornQaStoredMaterialStimulusResult QueueStoredMaterialStimulus(string target)
    {
        string normalizedTarget = TimberbornQaStoredMaterialStimulusTargets.Normalize(target);
        TimberbornFireSystem fireSystem = _runtime.RequireFireSystem();
        FireGrid grid = fireSystem.RequireInitializedGrid();
        TimberbornQaStoredMaterialInventoryTarget[] targets =
            TimberbornQaInventoryAdjustmentApi.FindStoredMaterialTargets(_entityRegistry, grid, normalizedTarget);
        if (targets.Length == 0)
        {
            throw new InvalidOperationException(
                $"No stocked stored-material inventory targets were found for QA target '{normalizedTarget}'. Run qa-adjust-inventory stored-materials first and keep the loaded save command-responsive.");
        }

        int[] queuedCellIndices = targets
            .SelectMany(static storedTarget => storedTarget.CellIndices)
            .Distinct()
            .OrderBy(static cellIndex => cellIndex)
            .ToArray();
        if (!_runtime.TryAllowExternalChange("qa_stored_material_stimulus", queuedCellIndices.Length))
        {
            return new TimberbornQaStoredMaterialStimulusResult(
                normalizedTarget,
                SetHeat: 15,
                QueuedHeatChangeCount: 0,
                Targets: Array.Empty<TimberbornQaStoredMaterialStimulusQueuedTarget>());
        }

        foreach (int index in queuedCellIndices)
            fireSystem.RegisterChange(new FireSimChange(CellIndex: index, SetHeat: 15));

        TimberbornQaStoredMaterialStimulusQueuedTarget[] queuedTargets = targets
            .Select(storedTarget =>
            {
                int cellIndex = storedTarget.CellIndices.First();
                (int x, int y, int z) = grid.FromIndex(cellIndex);
                return new TimberbornQaStoredMaterialStimulusQueuedTarget(
                    storedTarget.TargetKey,
                    storedTarget.TargetSpecId,
                    storedTarget.GoodId,
                    storedTarget.StockBefore,
                    cellIndex,
                    x,
                    y,
                    z,
                    storedTarget.CellIndices.Count);
            })
            .ToArray();

        TimberbornQaStoredMaterialStimulusResult result = new(
            normalizedTarget,
            SetHeat: 15,
            QueuedHeatChangeCount: queuedCellIndices.Length,
            queuedTargets);
        TimberbornQaStoredMaterialStimulusQueuedTarget primaryTarget = queuedTargets[0];
        _logSink.Info(
            "wildfire_timberborn_qa_stored_material_stimulus_queued " +
            $"target={TimberbornQaCommandBridge.FormatToken(result.Target)} " +
            $"target_count={result.Targets.Count} " +
            $"target_key={TimberbornQaCommandBridge.FormatToken(primaryTarget.TargetKey)} " +
            $"target_spec_id={TimberbornQaCommandBridge.FormatToken(primaryTarget.TargetSpecId)} " +
            $"target_good_id={TimberbornQaCommandBridge.FormatToken(primaryTarget.GoodId)} " +
            $"target_stock_before={primaryTarget.StockBefore} " +
            $"cell_index={primaryTarget.CellIndex} " +
            $"x={primaryTarget.X} " +
            $"y={primaryTarget.Y} " +
            $"z={primaryTarget.Z} " +
            $"set_heat={result.SetHeat} " +
            $"queued_heat_changes={result.QueuedHeatChangeCount}");

        return result;
    }

    private static string FormatNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatNumber(byte? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }
}
