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
    TimberbornPlayerFireAlertCounters Alerts,
    int DebugCells);

internal readonly record struct AshSnapshot(
    TimberbornAshFieldSummary Field,
    int Entries,
    TimberbornTaintedAshSoilPoisoningSummary Soil,
    TimberbornAshWaterWashoutSummary Washout,
    TimberbornFertileAshCollectionSummary Collection,
    int CollectedGoods);

public sealed partial class TimberbornFireRuntime
{
    internal TimberbornFireSystem? FireSystem => _fireSystem;
    internal TimberbornFireSystem? ReadySystem =>
        InitializationState == TimberbornRuntimeInitializationState.Ready && _fireSystem is { IsInitialized: true }
            ? _fireSystem : null;
    internal TimberbornRuntimeBindings? Bindings => _bindings;
    internal ITimberbornBeaverPositionProvider BeaverPositions { get; }
    internal TimberbornBeaverFieldExposureSnapshot LastExposure => _beaverFieldExposureTelemetry.LastSnapshot;
    internal TimberbornBeaverFieldBehaviorCounters BeaverBehavior => _beaverFieldBehaviorDispatcher.Counters;

    internal RuntimeOverview DescribeWorld() => new(_isLoaded, _fireSimParameterPresetState.CurrentPreset,
        _releaseSettings.GetSnapshot(), _compatibilityReport, _lastWorldImportSummary);

    internal PresentationSnapshot ReadPresentation() => new(_visualFieldSurface.SnapshotSmokeHeight(),
        _gpuFieldRenderer.Counters, _playerFireAlerts.Counters, _debugVisualSink.States.Count);

    internal bool TryReadAsh(int index, out TimberbornAshFieldEntry entry) =>
        _ashFieldService.TryGetEntry(index, out entry);

    internal AshSnapshot ReadAsh(uint tick)
    {
        SyncAshReadModelFromSimulator(tick);
        return new(_ashFieldService.LastSummary, _ashFieldService.Entries.Count, AshSoilSummary,
            _ashWaterWashoutSummary, _fertileAshCollectionService.LastSummary,
            _resources.LastAshReceipt is { RequiredContamination: 0 } clean ? clean.Collected : 0);
    }

    // A copy taken after FinishFullTick needs ash and worked soil at that same tick.
    internal uint? SynchronizeSaveTick()
    {
        if (ReadySystem is not { } fire) return null;
        SyncAshReadModelFromSimulator(fire.LastTick ?? 0);
        return fire.LastTick;
    }
}
