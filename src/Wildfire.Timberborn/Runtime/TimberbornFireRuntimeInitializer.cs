using System.Diagnostics;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Explosions;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainPhysics;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed class TimberbornFireRuntimeInitializer : ILoadableSingleton, IUpdatableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ITimberbornFireSimulatorFactory _simulatorFactory;
    private readonly MapSize _mapSize;
    private readonly ITerrainService _terrainService;
    private readonly ISoilMoistureService _soilMoistureService;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly ISoilContaminationService _soilContaminationService;
    private readonly MapIndexService _mapIndexService;
    private readonly IBlockService _blockService;
    private readonly EntityRegistry _entityRegistry;
    private readonly EntityService _entityService;
    private readonly ConstructionFactory _constructionFactory;
    private readonly ITerrainPhysicsService _terrainPhysicsService;
    private readonly TerrainDestroyer _terrainDestroyer;
    private readonly ExplosionOutcomeGatherer _explosionOutcomeGatherer;
    private readonly ExplosionService _explosionService;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly NativeResourceCoordinator _resources;
    private readonly TimberbornOwnedRuntimeDependencies _owned;

    public TimberbornFireRuntimeInitializer(
        TimberbornFireRuntime runtime,
        ITimberbornFireSimulatorFactory simulatorFactory,
        MapSize mapSize,
        ITerrainService terrainService,
        ISoilMoistureService soilMoistureService, IThreadSafeColumnTerrainMap columns,
        ISoilContaminationService soilContaminationService,
        MapIndexService mapIndexService,
        IBlockService blockService,
        EntityRegistry entityRegistry,
        EntityService entityService,
        ConstructionFactory constructionFactory,
        ITerrainPhysicsService terrainPhysicsService,
        TerrainDestroyer terrainDestroyer,
        ExplosionOutcomeGatherer explosionOutcomeGatherer,
        ExplosionService explosionService,
        NativeResourceCoordinator resources, TimberbornOwnedRuntimeDependencies owned)
    {
        _owned = owned;
        _columns = columns;
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _simulatorFactory = simulatorFactory ?? throw new ArgumentNullException(nameof(simulatorFactory));
        _mapSize = mapSize ?? throw new ArgumentNullException(nameof(mapSize));
        _terrainService = terrainService ?? throw new ArgumentNullException(nameof(terrainService));
        _soilMoistureService = soilMoistureService ?? throw new ArgumentNullException(nameof(soilMoistureService));
        _soilContaminationService = soilContaminationService ?? throw new ArgumentNullException(nameof(soilContaminationService));
        _mapIndexService = mapIndexService ?? throw new ArgumentNullException(nameof(mapIndexService));
        _blockService = blockService ?? throw new ArgumentNullException(nameof(blockService));
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _entityService = entityService ?? throw new ArgumentNullException(nameof(entityService));
        _constructionFactory = constructionFactory ?? throw new ArgumentNullException(nameof(constructionFactory));
        _terrainPhysicsService = terrainPhysicsService ?? throw new ArgumentNullException(nameof(terrainPhysicsService));
        _terrainDestroyer = terrainDestroyer ?? throw new ArgumentNullException(nameof(terrainDestroyer));
        _explosionOutcomeGatherer = explosionOutcomeGatherer ??
            throw new ArgumentNullException(nameof(explosionOutcomeGatherer));
        _explosionService = explosionService ?? throw new ArgumentNullException(nameof(explosionService));
        _logSink = new UnityTimberbornFireLogSink();
    }

    public void Load()
    {
        FireDispatchWarmup.DuringLoad(_logSink);
        _logSink.Info("wildfire_timberborn_runtime_initialize_deferred_until_update");
    }

    public void UpdateSingleton()
    {
        TimberbornRuntimeInitialization initialization = _runtime.Initialization;
        TimberbornRuntimeInitializationState previous = initialization.State;
        initialization.Update(ReadGrid, IsWorldReady, InitializeRuntime);
        if (initialization.State == previous)
        {
            return;
        }

        if (initialization.State == TimberbornRuntimeInitializationState.Ready)
        {
            FireGrid grid = initialization.Grid!.Value;
            _logSink.Info(
                "wildfire_timberborn_runtime_initialize_completed status=ready " +
                $"width={grid.Width} height={grid.Height} depth={grid.Depth}");
        }
        else if (initialization.State == TimberbornRuntimeInitializationState.Unsupported)
        {
            FireGrid grid = initialization.Grid!.Value;
            _logSink.Warning(
                "wildfire_timberborn_runtime_initialize_completed status=unsupported reason=map_too_large " +
                $"width={grid.Width} height={grid.Height} depth={grid.Depth} " +
                $"limit={TimberbornAutoDispatchPolicy.CellLimit}");
        }
        else if (initialization.Failure is { } exception)
        {
            _logSink.Warning(
                "wildfire_timberborn_runtime_initialize_failed " +
                $"message={TimberbornLog.FormatToken(exception.Message)} " +
                $"details={TimberbornLog.FormatToken(exception.ToString())}");
        }
    }

    private FireGrid ReadGrid()
    {
        if (_runtime.UsesOwnedInitialization) return _owned.Grid;
        Vector3Int terrainSize = _mapSize.TerrainSize;
        return new FireGrid(terrainSize.x, terrainSize.y, terrainSize.z);
    }

    private bool IsWorldReady()
    {
        int entityCount = TimberbornEntityComponentCells.EntityCount(_entityRegistry);
        if (entityCount > 0)
        {
            return !_runtime.UsesOwnedInitialization || _owned.SettleLoadedWorld();
        }

        int checks = _runtime.Initialization.ReadinessChecks;
        if (checks == 1 || checks % 30 == 0)
        {
            _logSink.Info(
                "wildfire_timberborn_runtime_initialize_waiting_for_entities " +
                $"attempt={checks} entity_count={entityCount}");
        }

        return false;
    }

    private void InitializeRuntime(FireGrid grid)
    {
        BlockObject[] blockObjects = TimberbornEntityComponentCells.BlockObjects(_entityRegistry).ToArray();
        _logSink.Info(
            "wildfire_timberborn_world_import_entity_snapshot " +
            $"attempt={_runtime.Initialization.ReadinessChecks} " +
            $"entity_count={TimberbornEntityComponentCells.EntityCount(_entityRegistry)} " +
            $"block_object_count={blockObjects.Length} " +
            $"sample_block_objects={TimberbornLog.FormatToken(TimberbornEntityComponentCells.FormatSampleBlockObjectNames(blockObjects))}");
        if (!_runtime.UsesOwnedInitialization)
        {
            InitializeLegacy(grid);
            return;
        }

        if (_simulatorFactory is not TimberbornComputeFireSimulatorFactory compute)
            throw new NotSupportedException("Owned runtime requires the complete native compute factory.");
        _runtime.InitializeOwned(grid, compute, CreateBindings(grid), _owned);
    }

    private TimberbornLegacyBindings CreateLegacyBindings(FireGrid grid, ITimberbornTreeBurnConsequenceApi trees) => new(
        BuildingBurnout: new TimberbornPausableBuildingBurnoutConsequenceApi(grid, _blockService),
        TreeBurn: new TimberbornLegacyTreeMutationGuard(_resources, trees),
        CropBurn: new TimberbornLegacyCropMutationGuard(_resources,
            new TimberbornTextureCropBurnConsequenceApi(_entityRegistry, _entityService, _logSink)),
        StructureRollback: new TimberbornStructureBurnDamageRollbackTargetApi(
            grid,
            _blockService,
            _logSink,
            entityService: _entityService,
            constructionFactory: _constructionFactory,
            terrainPhysicsService: _terrainPhysicsService,
            terrainDestroyer: _terrainDestroyer),
        StoredInventory: new TimberbornStockpileStoredGoodBurnInventoryApi(grid, _blockService, _entityRegistry),
        Shared: CreateBindings(grid));

    private TimberbornRuntimeBindings CreateBindings(FireGrid grid) => new(
        BlastRadius: new TimberbornExplosionServiceBlastRadiusApi(_explosionOutcomeGatherer, _explosionService),
        ExplosiveInfrastructure: new TimberbornDynamiteExplosiveInfrastructureTargetApi(grid, _blockService),
        DetonatorSafety: new TimberbornDetonatorFireSafetyTargetApi(grid, _blockService),
        TunnelFire: new TimberbornTunnelFireTargetApi(grid, _blockService),
        PathFire: new TimberbornPathInfrastructureFireTargetApi(grid, _blockService),
        PowerFire: new TimberbornPowerInfrastructureFireTargetApi(grid, _blockService),
        WaterFire: new TimberbornWaterInfrastructureFireTargetApi(grid, _blockService));

    // Only older FireSim saves index damage from imported cells. New worlds and
    // owned saves build their damage registry from native material ownership.
    private void InitializeLegacy(FireGrid grid)
    {
        TimberbornLiveBurnDamageTargets burnDamageTargets =
            TimberbornLiveBurnDamageTargetCollector.Collect(_entityRegistry, grid);
        TimberbornLiveCropBurnDamageTargets cropBurnDamageTargets =
            TimberbornLiveCropBurnDamageTargetCollector.Collect(_entityRegistry, grid);
        TimberbornBurnDamageService burnDamageService =
            new(burnDamageTargets.DescriptorCatalog, logSink: _logSink);
        burnDamageService.RegisterTargets(
            grid,
            burnDamageTargets.Registrations.Concat(cropBurnDamageTargets.Registrations),
            cropBurnDamageTargets.Descriptors);
        // The legacy constructor repaints every leftover tree. Wait until damage
        // registration succeeds, and never do this in a world with its own burn history.
        var trees = new TimberbornTextureTreeBurnConsequenceApi(_entityRegistry, _logSink);
        var bindings = CreateLegacyBindings(grid, trees);
        var providers = CreateLiveWorldCellSourceProviders();
        var import = new TimberbornWorldCellImporter(providers).Import(grid);
        _logSink.Info(
            $"wildfire_timberborn_runtime_initialize_started width={grid.Width} height={grid.Height} depth={grid.Depth} {import.Summary.StatusToken}");
        _runtime.InitializeLegacy(grid, import, _simulatorFactory, bindings, burnDamageService);
        _runtime.AttachNativeFireInputs(
            () => providers.SelectMany(provider => provider.Import(grid).Sources),
            changed => RefreshLegacyDamage(grid, burnDamageService, changed));
    }

    private void RefreshLegacyDamage(FireGrid grid, TimberbornBurnDamageService burnDamageService,
        IReadOnlyCollection<Guid> changedIds)
    {
        long started = Stopwatch.GetTimestamp();
        EntityComponent[] changedEntities = changedIds.Select(id => _entityRegistry.GetEntity(id))
            .Where(static entity => entity is not null).ToArray()!;
        var bodies = TimberbornLiveBurnDamageTargetCollector.CollectEntities(changedEntities, grid);
        long bodiesAt = Stopwatch.GetTimestamp();
        var plants = TimberbornLiveCropBurnDamageTargetCollector.CollectEntities(changedEntities, grid);
        long plantsAt = Stopwatch.GetTimestamp();
        var affectedKeys = changedIds.SelectMany(id => Enum.GetValues(typeof(NativeBurnTargetFamily))
            .Cast<NativeBurnTargetFamily>().Select(family => new TimberbornBurnDamageTargetKey(
                TimberbornBurnDamageIdentity.ForEntity(id, family)))).ToArray();
        if (burnDamageService.ReconcileNativeChanges(grid, affectedKeys, bodies.Registrations.Concat(plants.Registrations)))
            _logSink.Info($"wildfire_native_damage_membership_refreshed targets={burnDamageService.States.Count}");
        double milliseconds = 1000d / Stopwatch.Frequency;
        _logSink.Info(FormattableString.Invariant(
            $"wildfire_membership_profile changed_entities={changedIds.Count} bodies_ms={(bodiesAt - started) * milliseconds:F3} plants_ms={(plantsAt - bodiesAt) * milliseconds:F3} reconcile_ms={(Stopwatch.GetTimestamp() - plantsAt) * milliseconds:F3}"));
    }

    private ITimberbornWorldCellSourceProvider[] CreateLiveWorldCellSourceProviders()
    {
        return new ITimberbornWorldCellSourceProvider[]
        {
            new TimberbornTerrainWorldCellSourceProvider(
                _mapSize,
                _terrainService,
                _soilMoistureService,
                _soilContaminationService,
                _mapIndexService, _columns),
            new TimberbornNaturalResourceCellSourceProvider(_entityRegistry),
            new TimberbornInfrastructureCellSourceProvider(_entityRegistry),
            new TimberbornBuildingCellSourceProvider(_entityRegistry),
            new TimberbornStorageCellSourceProvider(_entityRegistry),
            new TimberbornWaterSourceCellSourceProvider(_entityRegistry),
        };
    }
}
