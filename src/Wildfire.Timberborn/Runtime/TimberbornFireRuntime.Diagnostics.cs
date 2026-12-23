namespace Wildfire.Timberborn.Runtime;

internal readonly record struct RuntimeOverview(
    bool Loaded,
    TimberbornFireSimParameterPreset Preset,
    WildfireReleaseSettingsSnapshot Settings,
    TimberbornCompatibilityReport Compatibility,
    TimberbornWorldCellImportSummary? Import);

internal readonly record struct PresentationSnapshot(
    TimberbornSmokeHeightTelemetry SmokeHeight,
    TimberbornGpuFieldRendererCounters Renderer,
    TimberbornPlayerFireAlertCounters Alerts);

internal readonly record struct AshSnapshot(
    TimberbornAshFieldSummary Field,
    int Entries,
    TimberbornTaintedAshSoilPoisoningSummary Soil,
    TimberbornAshWaterWashoutSummary Washout,
    GathererRange Gatherers,
    int CollectedGoods);

public sealed partial class TimberbornFireRuntime
{
    private GathererRangeSurvey? _gathererSurvey;

    internal TimberbornFireSystem? FireSystem => _fireSystem;
    internal TimberbornFireSystem? ReadySystem =>
        InitializationState == TimberbornRuntimeInitializationState.Ready && _fireSystem is { IsInitialized: true }
            ? _fireSystem : null;
    internal TimberbornRuntimeBindings? Bindings => _bindings;
    internal TimberbornBurnDamageService? CurrentDamage => _ownedSession?.Damage ?? _legacySession?.Damage;
    internal ITimberbornBeaverPositionProvider BeaverPositions { get; }
    internal TimberbornBeaverFieldExposureSnapshot LastExposure => _beaverFieldExposureTelemetry.LastSnapshot;
    internal TimberbornBeaverFieldBehaviorCounters BeaverBehavior => _beaverFieldBehaviorDispatcher.Counters;

    internal RuntimeOverview DescribeWorld() => new(_isLoaded, _fireSimParameterPresetState.CurrentPreset,
        _releaseSettings.GetSnapshot(), _compatibilityReport, _legacySession?.Summary);

    internal PresentationSnapshot ReadPresentation() => new(_visualFieldSurface.SnapshotSmokeHeight(),
        _gpuFieldRenderer.Counters, _playerFireAlerts.Counters);

    internal bool TryReadAsh(int index, out TimberbornAshFieldEntry entry) =>
        _ashFieldService.TryGetEntry(index, out entry);

    internal AshSnapshot ReadAsh(uint tick)
    {
        SyncAshReadModelFromSimulator(tick);
        if (!TimberbornStepLog.Enabled) SurveyGathererRange(tick);
        return new(_ashFieldService.LastSummary, _ashFieldService.Entries.Count, AshSoilSummary,
            _ashWaterWashoutSummary, _gathererSurvey?.Last ?? default,
            _resources.LastAshReceipt is { RequiredContamination: 0 } clean ? clean.Collected : 0);
    }

    // Only worker jobs collect ash. This survey counts flags near loose ash.
    // Step traces keep the sample published with the step. A player build
    // reads the current flag locations only for an explicit QA report.
    private void SurveyGathererRange(uint tick)
    {
        try
        {
            _gathererSurvey ??= new GathererRangeSurvey(
                new TimberbornGathererPostFertileAshCollectionAdapter(_entityRegistry, CurrentGrid).CountFlags);
            _gathererSurvey.Sample(_ashFieldService.Entries);
            if (_gathererSurvey.Last.Deposits > 0) _logSink.StepInfo(_gathererSurvey.Last.ToLogToken(tick));
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_fertile_ash_apply_failed tick={tick} message={TimberbornLog.FormatToken(exception.Message)}");
        }
    }

    // Keep ash and worked soil current before a simulator change or a save
    // taken after FinishFullTick. Neither needs the diagnostic range survey.
    internal uint? SynchronizeCurrentTick()
    {
        if (ReadySystem is not { } fire) return null;
        SyncAshReadModelFromSimulator(fire.LastTick ?? 0);
        return fire.LastTick;
    }
}
