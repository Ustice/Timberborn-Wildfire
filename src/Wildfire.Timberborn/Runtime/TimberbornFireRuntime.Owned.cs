using Timberborn.WaterSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>? _ownedSession;
    private TimberbornOwnedRuntimeDependencies? _ownedDependencies;
    private TimberbornOwnedStructureClosureApi? _ownedStructures;
    internal bool HasOwnedSavedState => _persistence.LoadedSnapshot?.OwnedMaterial is not null;
    internal bool UsesOwnedInitialization => HasOwnedSavedState || _persistence.HasNoSavedState;
    // Native New Game finishes its district center before spawning the starting beavers.
    // There is no fire to wait for until a fresh world's first runtime is published.
    internal bool CanBuildBeforeInitialFireField =>
        _persistence.HasNoSavedState && _fireSystem is null && InitializationFailure is null;

    internal void InitializeOwned(FireGrid grid, TimberbornComputeFireSimulatorFactory factory,
        TimberbornRuntimeBindings bindings, TimberbornOwnedRuntimeDependencies dependencies)
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Initializing || _fireSystem is not null)
            throw new InvalidOperationException("Owned initialization requires an unpublished runtime.");
        var saved = _persistence.LoadedSnapshot;
        if (_persistence.LoadFailure is not null || (saved is null ? !_persistence.HasNoSavedState : saved.OwnedMaterial is null))
            throw new InvalidOperationException("Owned initialization requires either complete saved authority or no prior Wildfire state.");
        if (dependencies.Grid != grid || saved is not null && saved.OwnedMaterial!.Grid != grid)
            throw new ArgumentException("Owned initialization and native world must share the complete world grid.");
        RunCompatibilityProbesIfNeeded();
        TimberbornCompatibilityRuntimeGate.ThrowIfRequiredProbesFailed(_compatibilityReport, _logSink);
        var heat = new TimberbornQueuedFireSimHeatPulseSink(grid);
        var contamination = new TimberbornQueuedStoredGoodContaminationPulseSink(grid);
        var blasts = new OwnedBlastQueue(bindings.BlastRadius, _resources.RequireDispatchInProgress);
        var hazards = new TimberbornStoredGoodHazardConsequenceSink(grid,
            () => TimberbornExplosiveInfrastructureConsequenceSettings.FromSnapshot(_releaseSettings.GetSnapshot()),
            blasts, heat, contamination);
        var textures = new TimberbornRuntimeBurnedTextureDeriver(_logSink) { Atlas = _structureAtlas };
        var native = dependencies.CreateEffects(hazards, _logSink, textures, FlareOil);
        TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>? owned = null;
        TimberbornFireSystem? system = null;
        TimberbornGpuIndirectFireRenderer? renderer = null;
        _initializingGrid = grid;
        try
        {
            // Both load reads still walk the full map. Start listening before
            // them so edits between the final audit and first tick are visible.
            dependencies.Capture.TrackTerrain(true);
            owned = saved is null
                ? TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareInitial(grid, dependencies.Capture.CaptureDuringScope,
                    world => TimberbornNativeInitialAccounting.ComposeNew(world, factory.CurrentPreset.Parameters),
                    factory.PrepareOwned, native.Effects, _resources)
                : TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareNativeRestore(saved,
                    factory.PrepareOwned, dependencies.Capture.CaptureForLifecycleDuringScope, native.Effects, _resources);
            var session = owned;
            bindings = bindings with { BurnDamageService = session.Damage };
            var currentDamage = new TimberbornCurrentBurnDamageState(() => session.Damage);
            system = TimberbornFireSystem.CreateOwned(session.Simulator,
                () => AdvanceOwnedRuntime(session, dependencies, native.Structures, blasts), _logSink,
                CreateDeltaConsumerSinks(bindings, grid, heat, contamination, currentDamage));
            var dispatcher = new TimberbornFixedCadenceFireDispatcher(system, TimberbornFireCadence.Default, _logSink, IsAutoDispatchEnabled);
            if (_savedFirePhase is { } ticks) dispatcher.RestorePhase(TimeSpan.FromTicks(ticks));
            // Native material reconciliation supplies births/retirements; legacy cell clearing
            // must not replace its active/archive authority. Natural ignition remains a field input.
            var preparedSystem = system;
            // A quick notification sent during initialization can expire behind
            // the loading screen. Wait for the first step after unpausing and
            // keep only the cell index, never the loaded snapshot.
            int openingFire = saved?.OwnedMaterial?.FirstBurningCell ?? -1;
            system.PrepareNativeInputs = () =>
            {
                if (openingFire >= 0)
                {
                    if (FireResponseEnabled && preparedSystem.LastTick is { } tick)
                        _playerFireAlerts.AnnounceRestoredFire(tick, openingFire);
                    openingFire = -1;
                }
                ClearSiteAsh(dependencies.Water);
                PrepareAir(dependencies.Water);
                PreparingFireTick?.Invoke(preparedSystem);
            };
            if (saved is not null)
            {
                TimberbornWildfirePersistenceCodec.RestoreAshState(_ashFieldService, saved, CurrentDayNumber());
                RestoreBeaverState(saved.BeaverBehavior);
            }
            heat.Attach(system); contamination.Attach(system);
            _resources.Attach(session.Simulator); system.HostDispatch = _resources;
            native.Presentation.ObserveScorch((id, plant) =>
            {
                var p = plant.Coordinates;
                if ((uint)p.x < grid.Width && (uint)p.y < grid.Height && (uint)p.z < grid.Depth)
                    _gpuFieldRenderer.Scorch.Record(id, grid.ToIndex(p.x, p.y, p.z));
            });
            var stumps = new StumpFlameAnchors();
            native.Presentation.ObserveStumps((id, level) =>
            {
                if (session.Registry.HasEntityBinding(id)) stumps.Record(session.Registry.TargetIdFor(id), level);
            });
            renderer = PrepareRenderer(system, grid);
            renderer?.AttachBurnPresentation(stumps, textures);
            native.Structures.Scorch = renderer?.Scorch;
            var presentation = session.Consumer.RehydratePresentation(native.Presentation);
            if (presentation.Any(result => result is OwnedPresentationResult.Unavailable or OwnedPresentationResult.NotLive))
                throw new InvalidOperationException("Saved owned presentation could not be restored to its native owner.");
            if (session.SynchronizeStructureClosure(native.Structures).Unavailable > 0)
                throw new InvalidOperationException("Saved owned structure closure is unavailable.");
            factory.PublishOwned(session.Simulator);
            _observedCellsReader = session.Simulator;
            _observedTransportReader = session.Simulator;
            ConfigureAlertGrid(grid);
            _onGround = index =>
            {
                var (x, y, z) = grid.FromIndex(index);
                return z > 0 && _scorchTerrain.GetTerrainHeightBelow(new UnityEngine.Vector3Int(x, y, z)) == z;
            };
            if (_savedScorch is not null && !_gpuFieldRenderer.Scorch.Restore(_savedScorch, grid.CellCount))
                _logSink.Warning("wildfire_ignored_invalid_ground_scorch");
            _gpuFieldRenderer.RefreshSoil(system.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);
            _bindings = bindings; _ownedSession = session; _ownedDependencies = dependencies; _ownedStructures = native.Structures;
            _fireSystem = system; _gpuIndirectRenderer = renderer; _dispatcher = dispatcher;
            _explosiveInfrastructureHeatPulseSink = heat; _storedGoodContaminationPulseSink = contamination;
            _gameUpdateId = 0; _nativeBoundaryUpdates.Clear(); _changedNativeEntities.Clear(); _vacatedTreeCells.Clear();
            _persistence.ReleaseRestoredSnapshot();
            _logSink.Info($"wildfire_owned_runtime_initialized origin={(saved is null ? "new_world" : "saved_world")} tick={system.LastTick} width={grid.Width} height={grid.Height} depth={grid.Depth} owners={session.Damage.States.Count}");
        }
        catch (Exception failure)
        {
            CleanupFailedPreparation(failure, () => dependencies.Capture.TrackTerrain(false), () => renderer?.Dispose(), () => system?.Dispose(),
                () => owned?.Dispose(), heat.Detach, contamination.Detach, ClearPreparedWorldState);
            throw;
        }
        finally { _initializingGrid = null; }
    }

    private void PrepareAir(IThreadSafeWaterMap water)
    {
        if (_ownedSession is not { } session) return;
        var simulator = session.Simulator;
        var steps = simulator.AirSteps;
        steps.ClearAirOffers();
        if ((_fans.Count == 0 && _towers.Count == 0) || !FireResponseEnabled) return;

        // A stationary publication proves both zero heat and zero smoke.
        // Skip the district stock survey and all range queries, but let
        // previously paid droplets age on the same successful step as usual.
        if (simulator.HasStationaryField())
        {
            AgeMist(steps);
            return;
        }
        if (CurrentGrid() is not { } grid) return;
        if (_towers.Count > 0) PrepareMist(steps, grid, water);
        if (_fans.Count > 0) PrepareFans(steps, grid);
    }

    private TimberbornOwnedStepDelivery? AdvanceOwnedRuntime(TimberbornOwnedWorldSession<TimberbornComputeFireSimulator> session,
        TimberbornOwnedRuntimeDependencies dependencies, TimberbornOwnedStructureClosureApi structures, OwnedBlastQueue blasts)
    {
        long started = Stopwatch.GetTimestamp();
        session.StartStageTrace();
        var result = session.AdvanceRuntimeNativeWorld(_resources, dependencies.Capture.ReadLifecycleDuringScope);
        session.MarkStage("dispatch");
        long advanced = Stopwatch.GetTimestamp();
        try
        {
            if (_bindings is { } bindings) _bindings = bindings with { BurnDamageService = session.Damage };
            _changedNativeEntities.Clear();
            if (result is not null && session.SynchronizeRuntimeStructureClosure(structures, _resources).Unavailable > 0)
                throw new InvalidOperationException("Owned structure closure is unavailable after a completed step.");
            if (result is not null) blasts.Deliver();
            session.FinishStageTrace(result?.Step.Tick, _logSink);
            double ms = 1000d / Stopwatch.Frequency;
            _logSink.StepInfo(FormattableString.Invariant($"wildfire_owned_runtime_profile tick={result?.Step.Tick} advance_ms={(advanced - started) * ms:F3} closure_ms={(Stopwatch.GetTimestamp() - advanced) * ms:F3} {session.LastLifecycleProfile} {dependencies.Capture.LastCaptureProfile}"));
            return result;
        }
        catch
        {
            if (result is not null) _resources.InvalidateIncompleteDispatch();
            throw;
        }
    }

    private TimberbornWildfirePersistenceSnapshot CaptureOwnedState()
    {
        var session = _ownedSession ?? throw new InvalidOperationException("Owned session is unavailable.");
        var snapshot = session.CaptureCurrentNativeWorld(_ashFieldService.SaveSnapshot(), _beaverFieldBehaviorDispatcher.CaptureState(),
            _ownedDependencies!.Capture.CaptureForLifecycleDuringScope);
        if (_bindings is { } bindings) _bindings = bindings with { BurnDamageService = session.Damage };
        return snapshot;
    }
}
