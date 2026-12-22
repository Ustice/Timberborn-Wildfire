using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireResponse;
using Timberborn.SingletonSystem;
using Timberborn.Localization;
using Timberborn.Modding;
using Timberborn.LevelVisibilitySystem;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TerrainSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime :
    ILoadableSingleton,
    IUnloadableSingleton,
    IUpdatableSingleton,
    ISaveableSingleton
{
    public const string FertileAshFieldGatherableTemplateName = "FertileAshField";

    private readonly ITimberbornFireLogSink _logSink;
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornFireDebugVisualStateSink _debugVisualSink;
    private readonly TimberbornGpuFieldRendererSink _gpuFieldRenderer;
    private readonly TimberbornPlayerFireAlertSink _playerFireAlerts;
    private readonly TimberbornPlayerFireAlertCameraFocus _playerFireAlertCameraFocus;
    private readonly BeaverFlameInjuries _flameInjuries = new();
    private readonly TimberbornBeaverFieldExposureTelemetry _beaverFieldExposureTelemetry;
    private readonly TimberbornBeaverFieldBehaviorDispatcher _beaverFieldBehaviorDispatcher;
    private readonly ILoc _loc;
    private readonly FireResponseCoverage _coverage;
    private readonly TimberbornEntityRegistryBeaverWorkerSpeedAdapter _smokeReactions;
    private readonly TimberbornAshFieldService _ashFieldService;
    private readonly TimberbornTaintedAshSoilPoisoningService _taintedAshSoilPoisoningService;
    private TimberbornAshWaterWashoutSummary _ashWaterWashoutSummary = TimberbornAshWaterWashoutSummary.Empty;
    private readonly TimberbornFertileAshCollectionService _fertileAshCollectionService;
    private readonly ISingletonLoader _singletonLoader;
    private readonly ISoilContaminationService _soilContaminationService;
    private readonly IDayNightCycle _dayNightCycle;
    private readonly WildfireReleaseSettings _releaseSettings;
    private readonly TimberbornFireSimParameterPresetState _fireSimParameterPresetState;
    private readonly ITimberbornWindProvider _windProvider;
    private TimberbornRuntimeBindings? _bindings;
    private TimberbornQueuedFireSimHeatPulseSink? _explosiveInfrastructureHeatPulseSink;
    private TimberbornQueuedStoredGoodContaminationPulseSink? _storedGoodContaminationPulseSink;
    private TimberbornFireSystem? _fireSystem;
    private TimberbornFixedCadenceFireDispatcher? _dispatcher;
    private TimberbornGpuIndirectFireRenderer? _gpuIndirectRenderer;
    private TimberbornWorldCellImportSummary? _lastWorldImportSummary;
    private readonly ITimberbornGpuVisualFieldSurface _visualFieldSurface;
    private readonly TimberbornAshFieldSynchronizer _ashFieldSynchronizer;
    private TimberbornCompatibilityReport _compatibilityReport = TimberbornCompatibilityReport.Placeholder;
    private bool _compatibilityProbesRan;
    private FireGrid? _initializingGrid;
    private long _gameUpdateId;
    private bool _isLoaded;
    private readonly TimberbornRuntimePersistence _persistence = new();
    private readonly StructureAtlas _structureAtlas;
    private readonly IBlockService _blocks;
    private readonly ITerrainService _scorchTerrain;
    private Func<int, bool>? _onGround;
    private string? _savedScorch;
    private readonly ILevelVisibilityService _levels;

    private readonly ModRepository _mods;

    internal bool MissingComputeBundle => _compatibilityReport.Results.Any(static result =>
        result.Name == "compute_shader_bundle" && result.Status == TimberbornCompatibilityProbeStatus.Failed &&
        result.Message.StartsWith("missing:", StringComparison.Ordinal));

    public TimberbornFireRuntime(
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        EntityRegistry entityRegistry,
        CharacterPopulation population,
        TimberbornPlayerFireAlertCameraFocus playerFireAlertCameraFocus,
        WildfireReleaseSettings releaseSettings,
        TimberbornFireSimParameterPresetState fireSimParameterPresetState,
        ITimberbornWindProvider windProvider,
        MapSize mapSize,
        ITerrainService terrainService,
        IBlockService blockService,
        ILevelVisibilityService levels,
        ISoilContaminationService soilContaminationService,
        MapIndexService mapIndexService,
        IDayNightCycle dayNightCycle,
        ISingletonLoader singletonLoader,
        NativeResourceCoordinator resources,
        ILoc loc,
        FireResponseCoverage coverage,
        StructureAtlas structureAtlas, ModRepository mods)
    {
        _mods = mods;
        _structureAtlas = structureAtlas;
        _coverage = coverage;
        _resources = resources;
        _blocks = blockService;
        _scorchTerrain = terrainService;
        _levels = levels;
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _releaseSettings = releaseSettings ?? throw new ArgumentNullException(nameof(releaseSettings));
        _fireSimParameterPresetState = fireSimParameterPresetState ??
            throw new ArgumentNullException(nameof(fireSimParameterPresetState));
        _windProvider = windProvider ?? throw new ArgumentNullException(nameof(windProvider));
        _singletonLoader = singletonLoader ?? throw new ArgumentNullException(nameof(singletonLoader));
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _soilContaminationService = soilContaminationService ??
            throw new ArgumentNullException(nameof(soilContaminationService));
        _dayNightCycle = dayNightCycle ?? throw new ArgumentNullException(nameof(dayNightCycle));
        _playerFireAlertCameraFocus = playerFireAlertCameraFocus ??
            throw new ArgumentNullException(nameof(playerFireAlertCameraFocus));
        _logSink = new UnityTimberbornFireLogSink();
        _debugVisualSink = new TimberbornFireDebugVisualStateSink();
        WildfireReleaseVisualSettings visualSettings =
            WildfireReleaseVisualSettings.FromSnapshot(_releaseSettings.GetSnapshot());
        _gpuFieldRenderer = new TimberbornGpuFieldRendererSink(
            visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface)),
            _logSink,
            visualSettings.ToGpuFieldRendererOptions());
        _playerFireAlerts = new TimberbornPlayerFireAlertSink(
            _playerFireAlertCameraFocus,
            _logSink);
        _beaverFieldExposureTelemetry = new TimberbornBeaverFieldExposureTelemetry(
            new TimberbornEntityRegistryBeaverPositionProvider(_entityRegistry, population),
            visualFieldSurface,
            _logSink);
        _loc = loc;
        _smokeReactions = new TimberbornEntityRegistryBeaverWorkerSpeedAdapter(_entityRegistry, loc);
        _beaverFieldBehaviorDispatcher = new TimberbornBeaverFieldBehaviorDispatcher(
            new TimberbornWorkerSpeedBeaverFieldBehaviorActuator(_smokeReactions), _logSink);
        _ashFieldService = new TimberbornAshFieldService(_logSink);
        _resources.FertilizerApplied += _ashFieldService.RecordApplication;
        _ashFieldSynchronizer = new TimberbornAshFieldSynchronizer(_ashFieldService, _logSink);
        _taintedAshSoilPoisoningService = new TimberbornTaintedAshSoilPoisoningService(
            UnavailableTimberbornTaintedAshSoilPoisoningAdapter.Instance,
            _logSink);
        _fertileAshCollectionService = new TimberbornFertileAshCollectionService(
            new TimberbornGathererPostFertileAshCollectionAdapter(_entityRegistry, CurrentGrid, _logSink),
            _logSink);
    }

    internal TimberbornRuntimeInitialization Initialization { get; } = new();

    public TimberbornRuntimeInitializationState InitializationState => Initialization.State;

    public Exception? InitializationFailure => Initialization.Failure;

    public void Load()
    {
        _resources.ResetForWorldLoad();
        Initialization.Unload();
        if (_ownedStructures is { } structures) _resources.TransferInventory(structures.Release);
        ResetRuntimeSession();
        WildfireBundles.Select(_mods);
        Initialization.Load();
        _isLoaded = true;
        LoadPersistentState();
        RunCompatibilityProbesIfNeeded();
        _logSink.Info(
            $"wildfire_timberborn_adapter_started cadence_interval_ms={TimberbornFireCadence.Default.Interval.TotalMilliseconds:F0}");
        TimberbornCompatibilityRuntimeGate.LogLoadState(
            _compatibilityReport,
            _logSink,
            TimberbornFireCadence.Default);
    }

    public void Unload()
    {
        _resources.ResetForWorldLoad();
        _logSink.Info(
            $"wildfire_timberborn_adapter_stopping game_update_id={_gameUpdateId} simulator_integrated={(_fireSystem is { IsInitialized: true }).ToString().ToLowerInvariant()}");
        Initialization.Unload();
        ResetRuntimeSession();
        WildfireBundles.Clear();
        _logSink.Info("wildfire_timberborn_adapter_stopped");
        _logSink.Info("wildfire_timberborn_runtime_unloaded");
    }

    private void ResetRuntimeSession()
    {
        _flameInjuries.Clear();
        _vacatedTreeCells.Clear();
        _changedNativeEntities.Clear();
        // On scene teardown native markers can already be destroyed. Unblocking
        // a workplace here would notify them and interrupt GPU disposal. Native
        // tokens die with their scene. Only a live reset needs to remove them.
        _ownedStructures = null;
        _ownedDependencies?.Capture.TrackTerrain(false);
        _ownedSession?.Dispose(); _ownedSession = null; _ownedDependencies = null;
        _fireSystem?.Dispose();
        _gpuIndirectRenderer?.Dispose();
        _gpuIndirectRenderer = null;
        _explosiveInfrastructureHeatPulseSink?.Detach();
        _storedGoodContaminationPulseSink?.Detach();
        _gpuFieldRenderer.Clear();
        _playerFireAlerts.Clear();
        _playerFireAlertCameraFocus.Clear();
        _beaverFieldBehaviorDispatcher.Clear();
        _ashSites.Clear();
        _ashFieldService.Clear();
        _taintedAshSoilPoisoningService.Clear();
        _ashWaterWashoutSummary = TimberbornAshWaterWashoutSummary.Empty;
        _fertileAshCollectionService.Clear();
        _dispatcher = null;
        _fireSystem = null;
        _lastWorldImportSummary = null;
        _ashFieldSynchronizer.Clear();
        _initializingGrid = null;
        _bindings = null;
        _explosiveInfrastructureHeatPulseSink = null;
        _storedGoodContaminationPulseSink = null;
        _persistence.Reset();
        _savedFirePhase = null;
        _debugVisualSink.Clear();
        _compatibilityReport = TimberbornCompatibilityReport.Placeholder;
        _compatibilityProbesRan = false;
        _gameUpdateId = 0;
        _nativeBoundaryUpdates.Clear();
        _isLoaded = false;
    }

    public void Save(ISingletonSaver singletonSaver)
    {
        _resources.ThrowIfSaveUnsafe();
        if (singletonSaver is null)
        {
            throw new ArgumentNullException(nameof(singletonSaver));
        }

        string? encoded = _persistence.EncodeForSave(InitializationState, CapturePersistentState);
        if (encoded is null)
        {
            _logSink.Info($"wildfire_timberborn_persistence_save_skipped initialization_state={InitializationState}");
            return;
        }

        var state = singletonSaver.GetSingleton(TimberbornWildfirePersistenceKeys.Singleton);
        state.Set(TimberbornWildfirePersistenceKeys.Snapshot, encoded);
        if ((_ownedSession is null ? _savedScorch : _gpuFieldRenderer.Scorch.Encode()) is { } scorch)
            state.Set(TimberbornWildfirePersistenceKeys.GroundScorch, scorch);
        if (_flameInjuries.Encode() is { } contacts)
            state.Set(TimberbornWildfirePersistenceKeys.FlameContacts, contacts);
        int? phase = _ownedSession is null ? _savedFirePhase : checked((int)_dispatcher!.Remainder.Ticks);
        if (phase.HasValue) state.Set(TimberbornWildfirePersistenceKeys.FirePhaseTicks, phase.Value);
        _logSink.Info(
            "wildfire_timberborn_persistence_saved " +
            $"initialization_state={InitializationState} " +
            $"preserved_original={(InitializationState != TimberbornRuntimeInitializationState.Ready).ToString().ToLowerInvariant()}");
    }

    // A view preference for the current settlement session only.
    internal bool FadeFireEffects { get; set; }

    public void UpdateSingleton()
    {
        if (_resources.IsIndeterminate) return;
        if (InitializationState != TimberbornRuntimeInitializationState.Ready)
        {
            return;
        }

        float visualIntensity = _releaseSettings.VisualIntensityScale;
        _gpuIndirectRenderer?.SetVisualIntensityScale(visualIntensity, FadeFireEffects);
        _gpuFieldRenderer.SetView(visualIntensity, _levels.MaxVisibleLevel);

        if (_dispatcher is null || _ownedSession is not null)
        {
            _gpuIndirectRenderer?.OnUpdate(_levels.MaxVisibleLevel);
            if (_ownedSession is { } session) session.Simulator.PrepareBaseline(session.Registry);
            return;
        }

        _gameUpdateId++;
        TimeSpan elapsed = TimeSpan.FromSeconds(Math.Max(0d, Time.deltaTime));
        _nativeBoundaryUpdates.Update(new TimberbornFireUpdate(_gameUpdateId, elapsed),
            _resources.RequiresSettledWater, DispatchFireUpdate);
        _gpuIndirectRenderer?.OnUpdate(_levels.MaxVisibleLevel);
    }

    // Native update supplies time above; this dispatch/completion path itself does not read Unity time.
    internal void DispatchFireUpdate(TimberbornFireUpdate update) =>
        _resources.ExcludeSavesDuringDispatch(() => DispatchFireUpdateCore(update));

    private void DispatchFireUpdateCore(TimberbornFireUpdate update)
    {
        bool awaitingFollowups = false;
        try
        {
            TimberbornFireDispatchResult result = _dispatcher!.Update(update);
            if (result.DidDispatch)
            {
                awaitingFollowups = true;
                if (result.Step is { } step) CompleteFireStep(step);
                awaitingFollowups = false;
#if WILDFIRE_QUIET_TRACE
                QuietDispatchTrace.Complete(result.Step?.Tick, update.GameUpdateId);
#elif WILDFIRE_STEP_MESSAGES
                _logSink.Info(
                    $"wildfire_timberborn_runtime_dispatched game_update_id={update.GameUpdateId} tick={result.Step?.Tick} delta_count={result.Step?.Deltas.Count}");
#endif
            }
        }
        catch (Exception exception)
        {
            if (awaitingFollowups) _resources.InvalidateIncompleteDispatch();
            try
            {
                _logSink.Warning(
                    $"wildfire_timberborn_runtime_dispatch_failed game_update_id={update.GameUpdateId} message=\"{exception.Message}\"");
            }
            catch
            {
                // Preserve the original failure after recording the correct safety state.
            }
            throw;
        }
    }

    internal event Action<Vector3>? Cough;
    internal TimberbornComputeFireSimulator? AudioField => _ownedSession?.Simulator;

    private void TryDispatchBeaverFieldBehavior(uint tick)
    {
        if (_fireSystem is not { IsInitialized: true } fireSystem)
        {
            return;
        }

        try
        {
            var grid = new FireGrid(fireSystem.Width!.Value, fireSystem.Height!.Value, fireSystem.Depth!.Value);
            TimberbornBeaverFieldExposureSnapshot beaverExposure = _beaverFieldExposureTelemetry.Sample(
                grid, tick, fireSystem.Simulator as TimberbornComputeFireSimulator, out var residents);
            _beaverFieldBehaviorDispatcher.Dispatch(beaverExposure, tick);
            if (fireSystem.Simulator is TimberbornComputeFireSimulator simulator)
                _flameInjuries.Observe(_entityRegistry, simulator, tick, residents);
            if (_beaverFieldBehaviorDispatcher.NewSmokeReactions is { Count: > 0 } warning)
                _playerFireAlerts.PublishSmokeWarning(tick, grid, warning, _loc.T(warning.MessageKey));
            if (Cough is { } cough && beaverExposure.ExposedBeavers != 0)
                foreach (var resident in beaverExposure.Classifications)
                    if (_beaverFieldBehaviorDispatcher.AppliedSlowdown(resident.BeaverId, tick))
                        cough(new(resident.X + .5f, resident.Z + .45f, resident.Y + .5f));
        }
        catch (TimberbornBeaverFieldDeliveryException)
        {
            throw; // Existing dispatch guard owns incomplete native/history delivery.
        }
        catch (Exception exception)
        {
            try
            {
                _logSink.Warning(
                    $"wildfire_timberborn_beaver_field_behavior_dispatch_failed tick={tick} message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
            }
            catch { /* Observation/preflight diagnostic failure cannot invalidate completed actor state. */ }
        }
    }

    private void TryApplyAshWorldEffects(uint tick)
    {
        try
        {
            if (_nativeAshSoil is null) _taintedAshSoilPoisoningService.Apply(tick, _ashFieldService.Entries);
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_tainted_ash_apply_failed tick={tick} message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
        }

        try
        {
            _fertileAshCollectionService.Apply(tick, _ashFieldService);
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_fertile_ash_apply_failed tick={tick} message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
        }

        try
        {
            if (_fireSystem is { } fire) _ashFieldSynchronizer.QueueDayDecay(fire, tick, CurrentDayNumber());
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_ash_decay_failed tick={tick} day={CurrentDayNumber()} message={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
        }
    }

    private void SyncAshReadModelFromSimulator(uint tick)
    {
        _ashFieldSynchronizer.Sync(_fireSystem, tick, CurrentDayNumber());
        _gpuFieldRenderer.RefreshSoil(tick, _ashFieldService.WorkedSoil);
    }

    internal void Initialize(
        FireGrid grid,
        IEnumerable<TimberbornCellSource> sources,
        ReadOnlySpan<WildfireMaterialField> companionFields,
        TimberbornWorldCellImportSummary worldImportSummary,
        ITimberbornFireSimulatorFactory simulatorFactory,
        TimberbornRuntimeBindings bindings,
        TimberbornFireCadence? cadence = null)
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Initializing || _fireSystem is not null)
        {
            throw new InvalidOperationException("Runtime initialization must prepare a new session before readiness is published.");
        }

        if (HasOwnedSavedState) throw new InvalidOperationException("Owned authority cannot enter legacy initialization.");

        RunCompatibilityProbesIfNeeded();
        TimberbornCompatibilityRuntimeGate.ThrowIfRequiredProbesFailed(_compatibilityReport, _logSink);
        TimberbornQueuedFireSimHeatPulseSink heatPulseSink = new(grid);
        TimberbornQueuedStoredGoodContaminationPulseSink contaminationPulseSink = new(grid);
        TimberbornFireSystem fireSystem = new(
            simulatorFactory,
            new TimberbornFireCellMapper(),
            _logSink,
            CreateDeltaConsumerSinks(bindings, grid, heatPulseSink, contaminationPulseSink));
        TimberbornGpuIndirectFireRenderer? renderer = null;
        _initializingGrid = grid;
        try
        {
            if (_persistence.LoadedSnapshot?.FireSim is { } fireSimSnapshot)
            {
                fireSystem.InitializeFromPersistentFireSimState(grid, sources, companionFields, fireSimSnapshot);
            }
            else
            {
                fireSystem.Initialize(grid, sources, companionFields);
            }

            if (!fireSystem.TryApplyPreset(_fireSimParameterPresetState.CurrentPreset))
            {
                throw new InvalidOperationException("The simulator cannot apply the selected fire preset.");
            }

            RestorePersistentConsequenceAndAshState(_persistence.LoadedSnapshot, bindings);
            renderer = PrepareRenderer(fireSystem, grid);
            heatPulseSink.Attach(fireSystem);
            contaminationPulseSink.Attach(fireSystem);
            _observedCellsReader = fireSystem.Simulator as ITimberbornCellFieldReader ??
                throw new InvalidOperationException("Warden response requires native cell observations.");
            _observedTransportReader = fireSystem.Simulator as ITimberbornTransportFieldReader ??
                throw new InvalidOperationException("Warden response requires native smoke observations.");
            _resources.Attach(fireSystem.Simulator!);
            fireSystem.HostDispatch = _resources;
            ConfigureAlertGrid(grid);
            _gpuFieldRenderer.RefreshSoil(fireSystem.LastTick ?? 0, _ashFieldService.WorkedSoil, initial: true);
            TimberbornFixedCadenceFireDispatcher dispatcher = new(
                fireSystem, cadence ?? TimberbornFireCadence.Default, _logSink, IsAutoDispatchEnabled);
            LogPreparedBindings(cadence ?? TimberbornFireCadence.Default);
            _logSink.Info(
                $"wildfire_timberborn_runtime_simulator_initialized width={fireSystem.Width} height={fireSystem.Height} depth={fireSystem.Depth} {worldImportSummary.StatusToken}");

            // Commit only after every setup/restore operation has completed. All
            // access and dispatch remain gated by lifecycle Ready until we return.
            _bindings = bindings;
            _fireSystem = fireSystem;
            _gpuIndirectRenderer = renderer;
            _explosiveInfrastructureHeatPulseSink = heatPulseSink;
            _storedGoodContaminationPulseSink = contaminationPulseSink;
            _lastWorldImportSummary = worldImportSummary;
            _dispatcher = dispatcher;
            _gameUpdateId = 0;
        _nativeBoundaryUpdates.Clear();
            _persistence.ReleaseRestoredSnapshot();
        }
        catch (Exception initializationFailure)
        {
            CleanupFailedPreparation(initializationFailure,
                () => renderer?.Dispose(),
                fireSystem.Dispose,
                heatPulseSink.Detach,
                contaminationPulseSink.Detach,
                ClearPreparedWorldState);
            throw;
        }
        finally
        {
            _initializingGrid = null;
        }
    }

    private TimberbornGpuIndirectFireRenderer? PrepareRenderer(TimberbornFireSystem fireSystem, FireGrid grid)
    {
        if (fireSystem.Simulator is not TimberbornComputeFireSimulator computeSim)
        {
            return null;
        }

        WildfireReleaseVisualSettings visualSettings = WildfireReleaseVisualSettings.FromSnapshot(_releaseSettings.GetSnapshot());
        TimberbornGpuIndirectFireRenderer renderer = new(
            computeSim, grid, _logSink, _windProvider, visualSettings.ToGpuIndirectFireRendererOptions());
        try
        {
            renderer.Initialize();
            if (_persistence.LoadedSnapshot?.FireSim is not null || HasOwnedSavedState)
            {
                renderer.SeedSmoothedFieldsFromRestoredBuffers(fireSystem.LastTick ?? 0);
            }

            return renderer;
        }
        catch (Exception preparationFailure)
        {
            CleanupFailedPreparation(preparationFailure, renderer.Dispose);
            throw;
        }
    }

    private static void CleanupFailedPreparation(Exception originalFailure, params Action[] cleanupSteps)
    {
        List<Exception> failures = new() { originalFailure };
        foreach (Action cleanup in cleanupSteps)
        {
            try
            {
                cleanup();
            }
            catch (Exception cleanupFailure)
            {
                failures.Add(cleanupFailure);
            }
        }

        if (failures.Count > 1)
        {
            throw new AggregateException("Runtime preparation and resource cleanup both failed.", failures);
        }
    }

    private void ClearPreparedWorldState()
    {
        _debugVisualSink.Clear();
        _gpuFieldRenderer.Clear();
        _playerFireAlerts.Clear();
        _playerFireAlertCameraFocus.Clear();
        _beaverFieldBehaviorDispatcher.Clear();
        _ashSites.Clear();
        _ashFieldService.Clear();
        _ashFieldSynchronizer.Clear();
    }

    public void RegisterHeat(int cellIndex, byte heat)
    {
        if (!TryAllowExternalChange("heat", 1))
        {
            return;
        }

        RequireFireSystem().RegisterHeat(cellIndex, heat);
    }

    private int CurrentDayNumber()
    {
        return Math.Max(0, _dayNightCycle.DayNumber);
    }

    internal bool CanAcceptFertileAsh(int cellIndex, byte limit) => _ashFieldService.CanAcceptFertileAsh(cellIndex, limit);

    public bool IsCellTaintedAsh(int cellIndex)
    {
        return _ashFieldService.TryGetEntry(cellIndex, out TimberbornAshFieldEntry entry) &&
            entry.Quality == WildfireAshQuality.Tainted;
    }

    private void LogPreparedBindings(TimberbornFireCadence cadence)
    {
        _logSink.Info($"wildfire_timberborn_runtime_configured cadence_interval_ms={cadence.Interval.TotalMilliseconds:F0}");
        foreach (string lane in new[]
        {
            "debug_visual_state",
            "gpu_field_renderer",
            "player_fire_alert",
            "building_burnout_access_block",
            "crop_burn_consequences",
            "tree_burn_consequences",
            "structure_burn_damage_rollback",
            "stored_goods_burn",
            "explosive_infrastructure",
            "detonator_fire_safety",
            "tunnel_fire",
            "path_infrastructure_fire",
            "power_infrastructure_fire",
            "water_infrastructure_fire",
            "ash_field",
        })
        {
            _logSink.Info($"wildfire_timberborn_delta_consequence_sink_bound lane={lane}");
        }
    }

    internal FireGrid? InitializedGrid => _fireSystem is { IsInitialized: true } fireSystem
        ? fireSystem.RequireInitializedGrid() : null;

    private FireGrid? CurrentGrid()
    {
        return _fireSystem is { IsInitialized: true } fireSystem
            ? new FireGrid(
                fireSystem.Width ?? throw new InvalidOperationException("Fire system width is unavailable."),
                fireSystem.Height ?? throw new InvalidOperationException("Fire system height is unavailable."),
                fireSystem.Depth ?? throw new InvalidOperationException("Fire system depth is unavailable."))
            : _initializingGrid;
    }

    private TimberbornWildfirePersistenceSnapshot CapturePersistentState()
    {
        if (_ownedSession is not null) return CaptureOwnedState();
        return new TimberbornWildfirePersistenceSnapshot(
            TimberbornWildfirePersistenceSnapshot.CurrentPersistenceVersion,
            _fireSystem?.CapturePersistentFireSimState(),
            _ashFieldService.SaveSnapshot(),
            _beaverFieldBehaviorDispatcher.CaptureState(),
            TimberbornWildfirePersistenceCodec.CaptureConsequences(_bindings?.BurnDamageService));
    }

    private void LoadPersistentState()
    {
        _savedFirePhase = null;
        _persistence.Load(() =>
        {
            if (!_singletonLoader.TryGetSingleton(TimberbornWildfirePersistenceKeys.Singleton, out var loader) ||
                !loader.Has(TimberbornWildfirePersistenceKeys.Snapshot)) return null;
            _savedScorch = loader.Has(TimberbornWildfirePersistenceKeys.GroundScorch)
                ? loader.Get(TimberbornWildfirePersistenceKeys.GroundScorch) : null;
            if (loader.Has(TimberbornWildfirePersistenceKeys.FlameContacts))
                _flameInjuries.Restore(loader.Get(TimberbornWildfirePersistenceKeys.FlameContacts));
            if (loader.Has(TimberbornWildfirePersistenceKeys.FirePhaseTicks))
                _savedFirePhase = loader.Get(TimberbornWildfirePersistenceKeys.FirePhaseTicks);
            return loader.Get(TimberbornWildfirePersistenceKeys.Snapshot);
        });

        if (_persistence.LoadFailure is { } exception)
        {
            Initialization.Fail(exception);
            _logSink.Warning(
                "wildfire_timberborn_persistence_load_failed " +
                $"message={TimberbornQaCommandBridge.FormatToken(exception.Message)} " +
                $"details={TimberbornQaCommandBridge.FormatToken(exception.ToString())}");
            return;
        }

        if (_persistence.LoadedSnapshot is { } snapshot)
        {
            _logSink.Info(
                "wildfire_timberborn_persistence_loaded " +
                $"version={snapshot.PersistenceVersion} " +
                $"firesim_saved={(snapshot.FireSim is not null).ToString().ToLowerInvariant()} " +
                $"ash_entries={snapshot.AshField.Entries.Count} " +
                $"beaver_behavior_entries={snapshot.BeaverBehavior.Entries.Count} " +
                $"consequence_burn_damage_entries={snapshot.Consequences.BurnDamageStates.Count}");
            return;
        }

        _logSink.Info("wildfire_timberborn_persistence_load_skipped reason=no_saved_state");
    }

    private void RestoreBeaverState(TimberbornBeaverFieldBehaviorSnapshot state)
    {
        _beaverFieldBehaviorDispatcher.RestoreState(state);
        _smokeReactions.RestoreActive(_beaverFieldBehaviorDispatcher.ActiveSmokeReactions);
    }

    private void RestorePersistentConsequenceAndAshState(
        TimberbornWildfirePersistenceSnapshot? snapshot, TimberbornRuntimeBindings bindings)
    {
        if (snapshot is null)
        {
            return;
        }

        var consequenceRestore = TimberbornWildfirePersistenceCodec.RestoreConsequences(bindings.BurnDamageService, snapshot.Consequences);
        if (consequenceRestore.LegacyUnmatchedDamagedTargets > 0)
            _logSink.Warning("wildfire_legacy_damage_identity_unrestorable " +
                $"targets={consequenceRestore.LegacyUnmatchedDamagedTargets} policy=skip_unmatched_damage " +
                "reason=runtime_object_hashes_cannot_identify_reloaded_entities");
        TimberbornWildfirePersistenceCodec.RestoreAshState(_ashFieldService, snapshot, CurrentDayNumber());
        RestoreBeaverState(snapshot.BeaverBehavior);
        _logSink.Info(
            "wildfire_timberborn_persistence_runtime_state_restored " +
            $"ash_entries={snapshot.AshField.Entries.Count} " +
            $"beaver_behavior_entries={snapshot.BeaverBehavior.Entries.Count} " +
            $"consequence_burn_damage_entries={snapshot.Consequences.BurnDamageStates.Count}");
    }

    private void ConfigureAlertGrid(FireGrid grid)
    {
        _playerFireAlerts.ConfigureGrid(grid, (cell, building) => _loc.T(_coverage.AlertKey(grid, cell, building)),
            key => _loc.T(key));
        _playerFireAlertCameraFocus.ConfigureGrid(grid);
    }

    private TimberbornFireDeltaConsumerSinks CreateDeltaConsumerSinks(
        TimberbornRuntimeBindings bindings,
        FireGrid grid,
        TimberbornQueuedFireSimHeatPulseSink heatPulseSink,
        TimberbornQueuedStoredGoodContaminationPulseSink contaminationPulseSink,
        ITimberbornBurnDamageTargetStateProvider? currentDamage = null)
    {
        TimberbornStoredGoodHazardConsequenceSink storedHazards = new(
            grid,
            () => TimberbornExplosiveInfrastructureConsequenceSettings.FromSnapshot(_releaseSettings.GetSnapshot()),
            bindings.BlastRadius,
            heatPulseSink,
            contaminationPulseSink);
        return new TimberbornFireDeltaConsumerSinks(
            debugVisualSink: _debugVisualSink,
            visualEffectSink: new TimberbornCompositeFireVisualEffectSink(_gpuFieldRenderer),
            alertSink: _playerFireAlerts,
            buildingBurnoutConsequenceSink: new TimberbornBuildingBurnoutConsequenceSink(bindings.BuildingBurnout),
            structureBurnDamageRollbackSink: new TimberbornStructureBurnDamageRollbackSink(
                bindings.StructureRollback, logSink: _logSink, burnDamageTargets: bindings.BurnDamageService),
            burnDamageSink: bindings.BurnDamageService,
            cropBurnConsequenceSink: new TimberbornCropBurnConsequenceSink(bindings.BurnDamageService, bindings.CropBurn),
            treeBurnConsequenceSink: new TimberbornTreeBurnConsequenceSink(bindings.BurnDamageService, bindings.TreeBurn, _logSink),
            storedGoodBurnConsequenceSink: new TimberbornStoredGoodBurnConsequenceSink(
                bindings.StoredInventory, storedHazards, logSink: _logSink, burnDamageTargets: bindings.BurnDamageService),
            explosiveInfrastructureConsequenceSink: new TimberbornExplosiveInfrastructureConsequenceSink(
                () => TimberbornExplosiveInfrastructureConsequenceSettings.FromSnapshot(_releaseSettings.GetSnapshot()),
                bindings.ExplosiveInfrastructure, _logSink),
            detonatorFireSafetySink: new TimberbornDetonatorFireSafetySink(
                () => _releaseSettings.GetSnapshot().IsDetonatorFireSafetyEnabled, bindings.DetonatorSafety, _logSink),
            tunnelFireSink: new TimberbornTunnelFireSink(
                () => TimberbornTunnelFireSettings.FromSnapshot(_releaseSettings.GetSnapshot()), bindings.TunnelFire, _logSink),
            pathInfrastructureFireSink: new TimberbornPathInfrastructureFireSink(
                bindings.PathFire, logSink: _logSink, burnDamageTargets: currentDamage ?? bindings.BurnDamageService),
            powerInfrastructureFireSink: new TimberbornPowerInfrastructureFireSink(
                bindings.PowerFire, logSink: _logSink, burnDamageTargets: currentDamage ?? bindings.BurnDamageService),
            waterInfrastructureFireSink: new TimberbornWaterInfrastructureFireSink(
                bindings.WaterFire, logSink: _logSink, burnDamageTargets: currentDamage ?? bindings.BurnDamageService),
            ashFieldSink: new TimberbornAshFieldSink(
                currentDamage ?? bindings.BurnDamageService, _ashFieldService, affectedCellContaminationProvider: IsAffectedCellContaminated));
    }

    private bool IsAffectedCellContaminated(int cellIndex)
    {
        FireGrid grid = _fireSystem?.RequireInitializedGrid() ??
            throw new InvalidOperationException("Fire system grid is unavailable.");
        (int x, int y, int z) = grid.FromIndex(cellIndex);
        return _soilContaminationService.SoilIsContaminated(new Vector3Int(x, y, z));
    }

    internal bool IsWildfireEnabled() => _releaseSettings.IsWildfireEnabled;

    private bool IsAutoDispatchEnabled()
    {
        return Initialization.State == TimberbornRuntimeInitializationState.Ready &&
            IsWildfireEnabled();
    }

    internal TimberbornFireSystem RequireFireSystem()
    {
        return _fireSystem ??
            throw new InvalidOperationException("Timberborn fire runtime must be initialized before registering simulator changes.");
    }

    private void RunCompatibilityProbesIfNeeded()
    {
        if (_compatibilityProbesRan)
        {
            return;
        }

        _compatibilityReport = TimberbornCompatibilityProbeCatalog.RunReleasePathProbes();
        _compatibilityProbesRan = true;
        TimberbornCompatibilityProbeLogger.Log(_compatibilityReport, _logSink);
    }

}
