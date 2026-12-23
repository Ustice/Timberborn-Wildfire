using static Wildfire.Timberborn.Qa.QaFieldText;
using static Wildfire.Timberborn.Runtime.TimberbornLog;

namespace Wildfire.Timberborn.Qa;

// Runtime events are space-delimited. Replies travel inside the command's
// message token. Keep their different field names and ordering explicit.
internal static class QaStimulusText
{
    internal static string Event(TimberbornQaDeltaStimulusResult result) =>
        "wildfire_timberborn_qa_delta_stimulus_queued " +
        $"target_selector={result.TargetSelector} " +
        Cell(result.CellIndex, result.X, result.Y, result.Z) +
        $"target_material={result.MaterialClass} " +
        $"companion_target_id={result.CompanionTargetId} " +
        $"initial_cell={result.InitialCell} " +
        $"set_heat={result.SetHeat} " +
        $"queued_heat_changes={result.QueuedHeatChangeCount} " +
        SmokeAndDamage(result, " ") + " " +
        HeatAndExposure(result, " ");

    internal static string Reply(TimberbornQaDeltaStimulusResult result) =>
        "queued_imported_field_stimulus_" +
        $"target_selector={result.TargetSelector}_" +
        $"target_material={result.MaterialClass}_" +
        $"companion_target_id={result.CompanionTargetId}_" +
        Target(result.CellIndex, result.X, result.Y, result.Z) +
        $"initial_cell={result.InitialCell}_" +
        $"set_heat={result.SetHeat}_" +
        $"set_ash={FormatNumber(result.SetAsh)}_" +
        $"set_ash_contamination={FormatNumber(result.SetAshContamination)}_" +
        $"queued_heat_changes={result.QueuedHeatChangeCount}_" +
        $"queued_ash_changes={FormatNumber(result.QueuedAshChangeCount)}_" +
        SmokeAndDamage(result, "_") +
        $"_sustained_heat_set_cell={FormatNumber(result.SustainedHeatSetCell)}_" +
        HeatAndExposure(result, "_");

    private static string SmokeAndDamage(TimberbornQaDeltaStimulusResult result, string separator) =>
        string.Join(separator,
            $"set_smoke={FormatNumber(result.SetSmoke)}",
            $"set_smoke_contamination={FormatNumber(result.SetSmokeContamination)}",
            $"queued_smoke_changes={FormatNumber(result.QueuedSmokeChangeCount)}",
            $"burn_damage_target_key={FormatToken(result.BurnDamageTargetKey)}",
            $"burn_damage_spec_id={FormatToken(result.BurnDamageSpecId)}",
            $"burn_damage_target_kind={FormatToken(result.BurnDamageTargetKind?.ToString())}",
            $"burn_damage_remaining_capacity={FormatNumber(result.BurnDamageRemainingCapacity)}",
            $"burn_damage_probe_fuel={FormatNumber(result.BurnDamageProbeFuel)}",
            $"burn_damage_spend_fuel={FormatNumber(result.BurnDamageSpendFuel)}",
            $"direct_target_kind={FormatToken(result.DirectTargetKind)}",
            $"direct_target_stable_id={FormatToken(result.DirectTargetStableId)}",
            $"direct_target_scanned_cells={FormatNumber(result.DirectTargetScannedCellCount)}",
            $"target_source={FormatToken(result.TargetSource)}",
            $"registered_burn_damage_targets={FormatNumber(result.RegisteredBurnDamageTargetCount)}",
            $"registered_crop_burn_targets={FormatNumber(result.RegisteredCropBurnTargetCount)}",
            $"registered_crop_burn_owned_cells={FormatNumber(result.RegisteredCropBurnOwnedCellCount)}");

    private static string HeatAndExposure(TimberbornQaDeltaStimulusResult result, string separator) =>
        string.Join(separator,
            $"sustained_heat_requested_cycles={FormatNumber(result.SustainedHeatRequestedCycleCount)}",
            $"sustained_heat_completed_cycles={FormatNumber(result.SustainedHeatCompletedCycleCount)}",
            $"sustained_heat_remaining_cycles={FormatNumber(result.SustainedHeatRemainingCycleCount)}",
            $"sustained_heat_queued_cycle={FormatNumber(result.SustainedHeatQueuedCycleNumber)}",
            $"beaver_exposure_target_beaver_id={FormatToken(result.BeaverExposureTargetBeaverId)}",
            $"beaver_exposure_target_beaver_x={FormatNumber(result.BeaverExposureTargetBeaverX)}",
            $"beaver_exposure_target_beaver_y={FormatNumber(result.BeaverExposureTargetBeaverY)}",
            $"beaver_exposure_target_beaver_z={FormatNumber(result.BeaverExposureTargetBeaverZ)}",
            $"beaver_exposure_target_candidate_cells={FormatNumber(result.BeaverExposureTargetCandidateCells)}",
            $"beaver_exposure_target_sampled_beavers={FormatNumber(result.BeaverExposureTargetSampledBeavers)}",
            $"beaver_exposure_target_skipped_no_position_api={FormatNumber(result.BeaverExposureTargetSkippedNoPositionApi)}",
            $"beaver_exposure_target_skipped_bounded_sampling={FormatNumber(result.BeaverExposureTargetSkippedBoundedSampling)}");

    internal static string CropRegistered(TimberbornBurnDamageRegistrationSummary result) =>
        "wildfire_timberborn_selected_crop_target_registered " +
        $"targets={result.TargetCount} " +
        $"owned_cells={result.OwnedCellCount}";

    internal static string Event(TimberbornQaBuildingBurnoutStimulusResult result) =>
        "wildfire_timberborn_qa_building_burnout_stimulus_queued " +
        Cell(result.CellIndex, result.X, result.Y, result.Z) +
        Burnout(result, " ");

    internal static string Reply(TimberbornQaBuildingBurnoutStimulusResult result) =>
        "queued_building_burnout_stimulus_" +
        Target(result.CellIndex, result.X, result.Y, result.Z) +
        Burnout(result, "_");

    private static string Burnout(TimberbornQaBuildingBurnoutStimulusResult result, string separator) =>
        string.Join(separator,
            $"scanned_cells={result.ScannedCellCount}",
            $"set_heat={result.SetHeat}",
            $"set_fuel={result.SetFuel}",
            $"queued_field_changes={result.QueuedFieldChangeCount}");

    internal static string Event(TimberbornQaWaterSuppressionStimulusResult result) =>
        "wildfire_timberborn_qa_water_suppression_queued " +
        $"target_selector={result.TargetSelector} " +
        Cell(result.CellIndex, result.X, result.Y, result.Z) +
        Suppression(result, " ");

    internal static string Reply(TimberbornQaWaterSuppressionStimulusResult result) =>
        "queued_water_suppression_stimulus_" +
        $"target_selector={result.TargetSelector}_" +
        Target(result.CellIndex, result.X, result.Y, result.Z) +
        Suppression(result, "_");

    private static string Suppression(TimberbornQaWaterSuppressionStimulusResult result, string separator) =>
        string.Join(separator,
            $"target_material={result.MaterialClass}",
            $"companion_target_id={result.CompanionTargetId}",
            $"target_soil_contamination={result.TargetSoilContamination}",
            $"affected_cell_contaminated={result.IsAffectedCellContaminated.ToString().ToLowerInvariant()}",
            $"contaminated_suppression_input={result.IsContaminatedSuppressionInput.ToString().ToLowerInvariant()}",
            $"badwater_suppression_input={result.IsBadwaterSuppressionInput.ToString().ToLowerInvariant()}",
            $"initial_cell={result.InitialCell}",
            $"set_water={result.SetWater}",
            $"queued_water_changes={result.QueuedWaterChangeCount}");

    internal static string Event(TimberbornQaAshWaterStimulusResult result) =>
        "wildfire_timberborn_qa_ash_water_stimulus_queued " +
        $"target={result.Target} " +
        $"ash_quality={result.AshQuality} " +
        Cell(result.CellIndex, result.X, result.Y, result.Z) +
        AshWater(result, " ");

    internal static string Reply(TimberbornQaAshWaterStimulusResult result) =>
        "queued_ash_water_stimulus_" +
        $"target={result.Target}_" +
        $"ash_quality={result.AshQuality}_" +
        Target(result.CellIndex, result.X, result.Y, result.Z) +
        AshWater(result, "_") +
        $"_expected_water_taint={result.ExpectedWaterTaint.ToString().ToLowerInvariant()}";

    private static string AshWater(TimberbornQaAshWaterStimulusResult result, string separator) =>
        string.Join(separator,
            $"target_material={result.MaterialClass}",
            $"companion_target_id={result.CompanionTargetId}",
            $"initial_cell={result.InitialCell}",
            $"set_ash={result.SetAsh}",
            $"set_ash_contamination={result.SetAshContamination}",
            $"set_water={result.SetWater}",
            $"queued_ash_changes={result.QueuedAshChangeCount}",
            $"queued_water_changes={result.QueuedWaterChangeCount}",
            $"expected_water_taint_attempts={result.ExpectedWaterTaintAttemptCount}");

    internal static string Event(TimberbornQaBurnDurationStimulusResult result) =>
        "wildfire_timberborn_qa_burn_duration_stimulus_queued " +
        $"target={result.Target} " +
        Cell(result.CellIndex, result.X, result.Y, result.Z) +
        Duration(result, " ");

    internal static string Reply(TimberbornQaBurnDurationStimulusResult result) =>
        "queued_burn_duration_stimulus_" +
        $"target={result.Target}_" +
        Target(result.CellIndex, result.X, result.Y, result.Z) +
        Duration(result, "_");

    private static string Duration(TimberbornQaBurnDurationStimulusResult result, string separator) =>
        string.Join(separator,
            $"target_material={result.MaterialClass}",
            $"companion_target_id={result.CompanionTargetId}",
            $"initial_cell={result.InitialCell}",
            $"initial_fuel={result.InitialFuel}",
            $"set_heat={result.SetHeat}",
            $"timeout_ticks={result.TimeoutTicks}",
            $"sustained_heat_ticks={result.SustainedHeatTicks}",
            $"queued_heat_changes={result.QueuedHeatChangeCount}");

    internal static string Event(TimberbornQaFireSimParameterPresetResult result) =>
        "wildfire_timberborn_fire_sim_preset_selected " +
        $"preset={FormatToken(result.Name)} " +
        Preset(result, " ");

    internal static string Reply(TimberbornQaFireSimParameterPresetResult result) =>
        "selected_fire_sim_preset_" +
        $"name={result.Name}_" +
        Preset(result, "_");

    internal static string PresetApplied(TimberbornQaFireSimParameterPresetResult result, bool applied) =>
        "wildfire_timberborn_fire_sim_preset_live_update " +
        $"preset={FormatToken(result.Name)} " +
        $"applied={applied.ToString().ToLowerInvariant()}";

    private static string Preset(TimberbornQaFireSimParameterPresetResult result, string separator) =>
        string.Join(separator,
            $"ignition={result.Parameters.IgnitionPoint}",
            $"water_ignition_penalty={result.Parameters.FireWaterIgnitionPenalty}");

    internal static string Event(TimberbornQaInventoryAdjustmentResult result) =>
        "wildfire_timberborn_qa_inventory_adjusted " +
        $"profile={FormatToken(result.Profile)} " +
        Inventory(result, " ");

    internal static string Reply(TimberbornQaInventoryAdjustmentResult result) =>
        "adjusted_inventory_" +
        $"profile={result.Profile}_" +
        Inventory(result, "_");

    private static string Inventory(TimberbornQaInventoryAdjustmentResult result, string separator) =>
        string.Join(separator,
            $"targets_scanned={result.TargetsScanned}",
            $"targets_adjusted={result.TargetsAdjusted}",
            $"explosives_added={result.ExplosivesAdded}",
            $"badwater_added={result.BadwaterAdded}",
            $"fertile_ash_added={result.FertileAshAdded}",
            $"logs_added={result.LogsAdded}");

    internal static string Event(TimberbornQaStoredMaterialStimulusResult result)
    {
        var primaryTarget = result.Targets[0];
        return
            "wildfire_timberborn_qa_stored_material_stimulus_queued " +
            $"target={FormatToken(result.Target)} " +
            $"target_count={result.Targets.Count} " +
            $"target_key={FormatToken(primaryTarget.TargetKey)} " +
            $"target_spec_id={FormatToken(primaryTarget.TargetSpecId)} " +
            $"target_good_id={FormatToken(primaryTarget.GoodId)} " +
            $"target_stock_before={primaryTarget.StockBefore} " +
            Cell(primaryTarget.CellIndex, primaryTarget.X, primaryTarget.Y, primaryTarget.Z) +
            $"set_heat={result.SetHeat} " +
            $"queued_heat_changes={result.QueuedHeatChangeCount}";
    }

    internal static string Reply(TimberbornQaStoredMaterialStimulusResult result)
    {
        // A blocked request still gets a reply, but queues no targets and emits no event.
        var primaryTarget = result.Targets.FirstOrDefault();
        var keys = result.Targets.Select(static item => item.TargetKey).Distinct(StringComparer.Ordinal);
        var goods = result.Targets.Select(static item => item.GoodId).Distinct(StringComparer.Ordinal);
        return
            "queued_stored_material_stimulus_" +
            $"target={result.Target}_" +
            $"target_count={result.Targets.Count}_" +
            $"target_key={FormatToken(primaryTarget?.TargetKey)}_" +
            $"target_spec_id={FormatToken(primaryTarget?.TargetSpecId)}_" +
            $"target_good_id={FormatToken(primaryTarget?.GoodId)}_" +
            $"target_stock_before={FormatNumber(primaryTarget?.StockBefore)}_" +
            $"target_index={FormatNumber(primaryTarget?.CellIndex)}_" +
            $"target_x={FormatNumber(primaryTarget?.X)}_" +
            $"target_y={FormatNumber(primaryTarget?.Y)}_" +
            $"target_z={FormatNumber(primaryTarget?.Z)}_" +
            $"target_keys={FormatToken(string.Join("|", keys))}_" +
            $"target_good_ids={FormatToken(string.Join("|", goods))}_" +
            $"set_heat={result.SetHeat}_" +
            $"queued_heat_changes={result.QueuedHeatChangeCount}";
    }

    private static string Cell(int index, int x, int y, int z) =>
        $"cell_index={index} x={x} y={y} z={z} ";

    private static string Target(int index, int x, int y, int z) =>
        $"target_index={index}_target_x={x}_target_y={y}_target_z={z}_";
}
