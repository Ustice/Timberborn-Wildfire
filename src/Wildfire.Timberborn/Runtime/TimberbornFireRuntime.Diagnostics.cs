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
    TimberbornFertileAshCollectionSummary Collection,
    int CollectedGoods);

public sealed partial class TimberbornFireRuntime
{
    private TimberbornFertileAshCollectionService? _gathererSurvey;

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
            _ashWaterWashoutSummary, _gathererSurvey?.LastSummary ?? TimberbornFertileAshCollectionSummary.Empty,
            _resources.LastAshReceipt is { RequiredContamination: 0 } clean ? clean.Collected : 0);
    }

    // Only worker jobs collect ash. This survey counts flags near loose ash.
    // Step traces keep the sample published with the step. A player build
    // reads the current flag locations only for an explicit QA report.
    private void SurveyGathererRange(uint tick)
    {
        try
        {
            _gathererSurvey ??= new TimberbornFertileAshCollectionService(
                new TimberbornGathererPostFertileAshCollectionAdapter(_entityRegistry, CurrentGrid), _logSink);
            _gathererSurvey.Apply(tick, _ashFieldService);
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_fertile_ash_apply_failed tick={tick} message={TimberbornLog.FormatToken(exception.Message)}");
        }
    }

    // A copy taken after FinishFullTick needs ash and worked soil at that same tick.
    internal uint? SynchronizeSaveTick()
    {
        if (ReadySystem is not { } fire) return null;
        SyncAshReadModelFromSimulator(fire.LastTick ?? 0);
        return fire.LastTick;
    }
}
