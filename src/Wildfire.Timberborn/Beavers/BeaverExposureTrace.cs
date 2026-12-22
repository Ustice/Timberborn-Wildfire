using System.Diagnostics;

namespace Wildfire.Timberborn.Beavers;

internal static class BeaverExposureTrace
{
    [Conditional("WILDFIRE_STEP_MESSAGES")]
    internal static void Dispatch(ITimberbornFireLogSink sink, uint? tick, string status,
        TimberbornBeaverFieldBehaviorCounters counters)
    {
        sink.Info(
            "wildfire_timberborn_beaver_field_behavior_dispatched " +
            $"status={TimberbornLog.FormatToken(status)} " +
            $"tick={FormatNumber(tick)} " +
            $"tracked_beavers={counters.TrackedBeaverCount} " +
            $"decisions_evaluated={counters.DecisionsEvaluated} " +
            $"smoke_decisions_applied={counters.SmokeDecisionsApplied} " +
            $"toxic_smoke_decisions_applied={counters.ToxicSmokeDecisionsApplied} " +
            $"fire_heat_decisions_applied={counters.FireHeatDecisionsApplied} " +
            $"noop_decisions_applied={counters.NoOpDecisionsApplied} " +
            $"decisions_skipped_cooldown={counters.DecisionsSkippedCooldown} " +
            $"decisions_skipped_batch={counters.DecisionsSkippedBatch} " +
            $"failed_decisions={counters.FailedDecisions} " +
            $"unsupported_decisions={counters.UnsupportedDecisions} " +
            $"recovery_actions={counters.RecoveryActions} " +
            $"smoke_exposed_samples={counters.SmokeExposedSamples} " +
            $"smoke_exposure_accumulated_samples={counters.SmokeExposureAccumulatedSamples} " +
            $"smoke_coughing_entered={counters.SmokeCoughingEntered} " +
            $"smoke_coughing_recovered={counters.SmokeCoughingRecovered} " +
            $"smoke_coughing_slowdowns_applied={counters.SmokeCoughingSlowdownsApplied} " +
            $"smoke_coughing_slowdowns_recovered={counters.SmokeCoughingSlowdownsRecovered} " +
            $"smoke_recovery_decays={counters.SmokeRecoveryDecays} " +
            $"smoke_choking_slowdowns_applied={counters.SmokeChokingSlowdownsApplied} " +
            $"smoke_choking_slowdowns_recovered={counters.SmokeChokingSlowdownsRecovered} " +
            $"toxic_smoke_exposed_beavers={counters.ToxicSmokeExposedBeavers} " +
            $"toxic_smoke_exposure_accumulated_samples={counters.ToxicSmokeExposureAccumulatedSamples} " +
            $"toxic_smoke_recovery_decays={counters.ToxicSmokeRecoveryDecays} " +
            $"fire_heat_exposed_beavers={counters.FireHeatExposedBeavers} " +
            $"fire_heat_active_flame_contacts={counters.FireHeatActiveFlameContacts} " +
            "fire_heat_contact_basis=nearby_visual_proxy " +
            $"fire_heat_recovery_decays={counters.FireHeatRecoveryDecays} " +
            $"persistence_saves={counters.PersistenceSaveCount} " +
            $"persistence_loads={counters.PersistenceLoadCount}");
    }

    [Conditional("WILDFIRE_STEP_MESSAGES")]
    internal static void Sample(ITimberbornFireLogSink sink, uint? tick,
        TimberbornBeaverFieldExposureSnapshot snapshot, bool settled)
    {
        sink.Info(
            "wildfire_timberborn_beaver_field_exposure_sampled " +
            $"tick={FormatNumber(tick)} " +
            $"available={snapshot.IsAvailable.ToString().ToLowerInvariant()} " +
            $"reason={TimberbornLog.FormatToken(snapshot.UnavailableReason)} " +
            $"sampled_beavers={snapshot.SampledBeavers} " +
            $"exposed_beavers={snapshot.ExposedBeavers} " +
            $"respiratory_cells={snapshot.RespiratoryExposureCells} " +
            $"burn_cells={snapshot.BurnExposureCells} " +
            $"toxic_cells={snapshot.ToxicExposureCells} " +
            $"steam_cells={snapshot.SteamCells} " +
            $"tainted_aftermath_cells={snapshot.TaintedAftermathCells} " +
            $"skipped_no_position_api={snapshot.SkippedNoPositionApi} " +
            $"skipped_bounded_sampling={snapshot.SkippedBoundedSampling} settled={settled} living_only=true");
    }

    // The explicit per-resident probe also works with step logging disabled.
    internal static void Residents(ITimberbornFireLogSink sink, uint? tick,
        TimberbornBeaverFieldExposureSnapshot snapshot)
    {
        foreach (var classification in snapshot.Classifications.ToArray())
            sink.Info(
                "wildfire_timberborn_beaver_field_exposure_beaver_sampled " +
                $"tick={FormatNumber(tick)} " +
                $"beaver_id={TimberbornLog.FormatToken(classification.BeaverId)} " +
                $"x={classification.X} " +
                $"y={classification.Y} " +
                $"z={classification.Z} " +
                $"firegrid_x={classification.X} " +
                $"firegrid_y={classification.Y} " +
                $"firegrid_z={classification.Z} " +
                $"world_x={FormatFloat(classification.WorldX)} " +
                $"world_y={FormatFloat(classification.WorldY)} " +
                $"world_z={FormatFloat(classification.WorldZ)} " +
                $"candidate_cells={classification.CandidateCellCount} " +
                $"sampled_cells={classification.SampledCellCount} " +
                $"cell_indices={FormatCellIndices(classification.CellIndices)} " +
                $"has_exposure={classification.HasExposure.ToString().ToLowerInvariant()} " +
                $"respiratory_cells={classification.RespiratoryExposureCells} " +
                $"burn_cells={classification.BurnExposureCells} " +
                $"contaminated_smoke_cells={classification.ContaminatedSmokeCells} " +
                $"toxic_cells={classification.ToxicExposureCells} " +
                $"steam_cells={classification.SteamCells} " +
                $"tainted_aftermath_cells={classification.TaintedAftermathCells} " +
                $"max_fire={FormatFloat(classification.MaxFire)} " +
                $"max_smoke={FormatFloat(classification.MaxSmoke)} " +
                $"max_smoke_contamination={FormatFloat(classification.MaxSmokeContamination)} " +
                $"max_steam={FormatFloat(classification.MaxSteam)} " +
                $"max_ash={FormatFloat(classification.MaxAsh)} " +
                $"max_ash_contamination={FormatFloat(classification.MaxAshContamination)}");
    }

    private static string FormatNumber(uint? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "placeholder";
    }

    private static string FormatFloat(float value)
    {
        return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string FormatCellIndices(IReadOnlyList<int> cellIndices)
    {
        return cellIndices.Count == 0
            ? "none"
            : string.Join(",", cellIndices.Select(static cellIndex =>
                cellIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }
}
