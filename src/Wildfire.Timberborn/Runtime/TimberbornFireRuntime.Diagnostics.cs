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
    int CollectedGoods);

public sealed partial class TimberbornFireRuntime
{
#if WILDFIRE_STEP_MESSAGES
    internal event Action<uint>? TracingAsh;
#endif

#if WILDFIRE_STAGE_TRACE
    internal ITimberbornFireLogSink StageLog => _logSink;
#endif

    internal TimberbornFireSystem? FireSystem => _fireSystem;
    internal TimberbornFireSystem? ReadySystem =>
        InitializationState == TimberbornRuntimeInitializationState.Ready && _fireSystem is { IsInitialized: true }
            ? _fireSystem : null;
    internal TimberbornRuntimeBindings? Bindings => _bindings;
    internal TimberbornBurnDamageService? CurrentDamage => _ownedSession?.Damage ?? _legacySession?.Damage;
    internal TimberbornBeaverFieldExposureSnapshot LastExposure => _residents.LastExposure;
    internal TimberbornBeaverFieldBehaviorCounters BeaverBehavior => _residents.Counters;

    internal RuntimeOverview DescribeWorld() => new(_isLoaded, _fireSimParameterPresetState.CurrentPreset,
        _releaseSettings.GetSnapshot(), _compatibilityReport, _legacySession?.Summary);

    internal PresentationSnapshot ReadPresentation() => new(_visualFieldSurface.SnapshotSmokeHeight(),
        _gpuFieldRenderer.Counters, _playerFireAlerts.Counters);

    internal IReadOnlyDictionary<int, TimberbornAshFieldEntry> AshEntries => _ashFieldService.Entries;

    internal AshSnapshot ReadAsh(uint tick)
    {
        SyncAshReadModelFromSimulator(tick);
        return new(_ashFieldService.LastSummary, _ashFieldService.Entries.Count, AshSoilSummary,
            _ashWaterWashoutSummary,
            _resources.LastAshReceipt is { RequiredContamination: 0 } clean ? clean.Collected : 0);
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
