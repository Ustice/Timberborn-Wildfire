using System.Runtime.ExceptionServices;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    public void Unload()
    {
        ReleaseWorld(unloading: true);
        _logSink.Info("wildfire_timberborn_adapter_stopped");
        _logSink.Info("wildfire_timberborn_runtime_unloaded");
    }

    private void ReleaseWorld(bool unloading)
    {
        // A rejected reset must leave the current world and its transaction intact.
        _resources.ResetForWorldLoad();
        Initialization.Unload();

        // Only a live reset removes workplace blocks. Unblocking during scene
        // teardown would notify native markers that may already be destroyed.
        if (!unloading && _ownedStructures is { } structures) _resources.TransferInventory(structures.Release);

        var cleanup = new WorldCleanup();
        if (unloading)
        {
            cleanup.Attempt(() => _logSink.Info(
                $"wildfire_timberborn_adapter_stopping game_update_id={_gameUpdateId} simulator_integrated={(_fireSystem is { IsInitialized: true }).ToString().ToLowerInvariant()}"));
        }

        ReleaseSimulation(cleanup);
        ClearPreparedWorldState(cleanup);
        DiscardWorldState();
        if (unloading) WildfireBundles.Clear();
        cleanup.ThrowIfFailed();
    }

    private void ReleaseSimulation(WorldCleanup cleanup)
    {
        _residents.ResetEffects();
        _vacatedTreeCells.Clear();
        _changedNativeEntities.Clear();
        _ownedStructures = null;
        cleanup.Attempt(() => _ownedDependencies?.Capture.ReleaseWorld());
        cleanup.Attempt(() => _ownedSession?.Dispose());
        _ownedSession = null;
        _ownedDependencies = null;
        cleanup.Attempt(() => _fireSystem?.Dispose());
        cleanup.Attempt(() => _gpuIndirectRenderer?.Dispose());
        _gpuIndirectRenderer = null;
        _storedGoodPulses?.Detach();
        _storedGoodPulses = null;
    }

    private void DiscardWorldState()
    {
        _taintedAshSoilPoisoningService.Clear();
        _ashWaterWashoutSummary = TimberbornAshWaterWashoutSummary.Empty;
        _dispatcher = null;
        _fireSystem = null;
        _initializingGrid = null;
        _bindings = null;
        _legacySession = null;
        _persistence.Reset();
        _savedScorch = null;
        _savedPaths = null;
        _savedFirePhase = null;
        _compatibilityReport = TimberbornCompatibilityReport.Placeholder;
        _compatibilityProbesRan = false;
        _gameUpdateId = 0;
        _nativeBoundaryUpdates.Clear();
        _isLoaded = false;
    }

    private void CleanupFailedPreparation(Exception originalFailure, params Action[] releases)
    {
        var cleanup = new WorldCleanup();
        foreach (var release in releases) cleanup.Attempt(release);
        ClearPreparedWorldState(cleanup);
        cleanup.ThrowIfFailed(originalFailure);
    }

    // Failed preparation also releases live observations, but the original
    // save and its side data must survive until a replacement is ready.
    private void ClearPreparedWorldState(WorldCleanup cleanup)
    {
        ClearFieldObservations();
        _onGround = null;
        cleanup.Attempt(_gpuFieldRenderer.Clear);
        _playerFireAlerts.Clear();
        cleanup.Attempt(_playerFireAlertCameraFocus.Clear);
        cleanup.Attempt(_residents.ClearSmoke);
        _ashSites.Clear();
        _ashFieldService.Clear();
        _ashFieldSynchronizer.Clear();
    }

    // Isolate independent callbacks. Preserve a lone failure and its stack,
    // or report all failures in order, starting with the preparation error.
    private sealed class WorldCleanup
    {
        private readonly List<Exception> _failures = new();

        internal void Attempt(Action release)
        {
            try { release(); }
            catch (Exception failure) { _failures.Add(failure); }
        }

        internal void ThrowIfFailed(Exception? preparationFailure = null)
        {
            if (_failures.Count == 0) return;
            if (preparationFailure is not null) _failures.Insert(0, preparationFailure);
            if (_failures.Count == 1) ExceptionDispatchInfo.Capture(_failures[0]).Throw();
            throw new AggregateException("Wildfire world cleanup failed.", _failures);
        }
    }
}
