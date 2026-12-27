using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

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
        var blasts = new OwnedBlastQueue(bindings.BlastRadius, _resources.RequireDispatchInProgress);
        var pulses = new StoredGoodPulses(grid, blasts, _releaseSettings);
        var textures = new TimberbornRuntimeBurnedTextureDeriver(_logSink) { Atlas = _structureAtlas };
        var native = dependencies.CreateEffects(pulses.Consequences, _logSink, textures, FlareOil);
        TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>? owned = null;
        TimberbornFireSystem? system = null;
        TimberbornGpuIndirectFireRenderer? renderer = null;
        _initializingGrid = grid;
        try
        {
            // Both load reads still walk the full map. Start listening before
            // them so edits between the final audit and first tick are visible.
            dependencies.Capture.BeginWorld();
            owned = saved is null
                ? TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareInitial(grid, dependencies.Capture.CaptureDuringScope,
                    world => TimberbornNativeInitialAccounting.ComposeNew(world, factory.CurrentPreset.Parameters),
                    factory.PrepareOwned, native.Effects, _resources)
                : TimberbornOwnedWorldSession<TimberbornComputeFireSimulator>.PrepareNativeRestore(saved,
                    factory.PrepareOwned, dependencies.Capture.CaptureForLifecycleDuringScope, native.Effects, _resources);
            var session = owned;
            if (saved is not null) dependencies.Brush.Restore(session.Damage);
            system = TimberbornFireSystem.CreateOwned(session.Simulator,
                () => AdvanceOwnedRuntime(session, dependencies, native.Structures, blasts), _logSink,
                CreateDeltaConsumerSinks(bindings, session));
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
                _fertilizerCleanup.Prepare(preparedSystem, _ashFieldService);
                ClearSiteAsh(dependencies.Water);
                PrepareAir();
                PreparingFireTick?.Invoke(preparedSystem);
            };
            if (saved is not null)
            {
                TimberbornWildfirePersistenceCodec.RestoreAshState(_ashFieldService, saved, CurrentDayNumber());
                _residents.RestoreSmoke(saved.BeaverBehavior);
            }
            pulses.Attach(system);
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
            ConfigureAlertGrid(grid);
            _onGround = index =>
            {
                var (x, y, z) = grid.FromIndex(index);
                return z > 0 && _scorchTerrain.GetTerrainHeightBelow(new UnityEngine.Vector3Int(x, y, z)) == z;
            };
            if (_savedScorch is not null && !_gpuFieldRenderer.Scorch.Restore(_savedScorch, grid.CellCount))
                _logSink.Warning("wildfire_ignored_invalid_ground_scorch");
            _gpuFieldRenderer.Scorch.BindPaths(grid, _onGround, dependencies.GroundPaths(grid), _savedPaths);
            _gpuFieldRenderer.RefreshSoil(system.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);
            _logSink.Info($"wildfire_owned_runtime_initialized origin={(saved is null ? "new_world" : "saved_world")} tick={system.LastTick} width={grid.Width} height={grid.Height} depth={grid.Depth} owners={session.Damage.States.Count}");

            PublishPreparedSystem(system, dispatcher, renderer, bindings, pulses);
            _ownedSession = session;
            _ownedDependencies = dependencies;
            _ownedStructures = native.Structures;
            _changedNativeEntities.Clear();
            _vacatedTreeCells.Clear();
        }
        catch (Exception failure)
        {
            CleanupFailedPreparation(failure, () => dependencies.Capture.ReleaseWorld(), () => renderer?.Dispose(), () => system?.Dispose(),
                () => owned?.Dispose(), pulses.Detach);
            throw;
        }
        finally { _initializingGrid = null; }
    }

    internal void NotifyPath(Guid id, UnityEngine.Vector3Int p, bool present)
    {
        if (_ownedSession is not { } session) return;
        var grid = session.Simulator.Grid;
        if (TimberbornEntityComponentCells.IsInsideGrid(p, grid))
            _gpuFieldRenderer.Scorch.SetPath(grid.ToIndex(p.x, p.y, p.z), id, present);
    }

    private void PrepareAir()
    {
        if (_ownedSession is not { } session) return;
        var simulator = session.Simulator;
        var steps = simulator.AirSteps;
        steps.ClearAirOffers();
        if (!FireResponseEnabled) return;
        if (SmokeControls.Chimneys.Count > 0 && CurrentGrid() is { } area)
            SmokeControls.PrepareExhaust(simulator, area);
        if (!SmokeControls.HasDevices) return;

        // A stationary publication proves both zero heat and zero smoke.
        // Skip the district stock survey and all range queries, but let
        // previously paid droplets age on the same successful step as usual.
        if (simulator.HasStationaryField())
        {
            SmokeControls.AgeMist(steps);
            return;
        }
        if (CurrentGrid() is { } grid) SmokeControls.Prepare(steps, grid);
    }

    private TimberbornOwnedStepDelivery? AdvanceOwnedRuntime(TimberbornOwnedWorldSession<TimberbornComputeFireSimulator> session,
        TimberbornOwnedRuntimeDependencies dependencies, TimberbornOwnedStructureClosureApi structures, OwnedBlastQueue blasts)
    {
        long started = StepClock.Now;
        session.StartStageTrace();
        var result = session.AdvanceRuntimeNativeWorld(_resources, dependencies.Capture.ReadLifecycleDuringScope,
            workedSoil: _ashFieldService.WorkedSoil);
        SmokeControls.FinishExhaust(result is not null);
        session.MarkStage("dispatch");
        long advanced = StepClock.Now;
        try
        {
            _changedNativeEntities.Clear();
            if (result is not null && session.SynchronizeRuntimeStructureClosure(structures, _resources).Unavailable > 0)
                throw new InvalidOperationException("Owned structure closure is unavailable after a completed step.");
            if (result is not null)
            {
                _resources.RequireDispatchInProgress();
                dependencies.Brush.AfterStep(session.Damage);
                blasts.Deliver();
            }
            session.FinishStageTrace(result?.Step.Tick, _logSink);
            long completed = StepClock.Now;
            _logSink.StepInfo(
                $"wildfire_owned_runtime_profile tick={result?.Step.Tick} " +
                $"advance_ms={StepClock.FormatMs(started, advanced)} closure_ms={StepClock.FormatMs(advanced, completed)} " +
                $"{session.LastLifecycleProfile} {dependencies.Capture.LastCaptureProfile}");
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
        return session.CaptureCurrentNativeWorld(_ashFieldService.SaveSnapshot(), _residents.CaptureSmoke(),
            _ownedDependencies!.Capture.CaptureForLifecycleDuringScope);
    }
}
