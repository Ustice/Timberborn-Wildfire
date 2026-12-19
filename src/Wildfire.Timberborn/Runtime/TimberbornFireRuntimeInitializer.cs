using System.Linq.Expressions;
using Wildfire.Timberborn.Resources;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.BaseComponentSystem;
using Timberborn.ConstructionSites;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Explosions;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SimpleOutputBuildings;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.Stockpiles;
using Timberborn.TerrainPhysics;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using System.Diagnostics;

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
        // The runtime releases the snapshot during initialization. Only a
        // successful transition to Ready can announce an existing fire.
        var saved = _runtime.PendingOwnedSave;
        initialization.Update(ReadGrid, IsWorldReady, InitializeRuntime);
        if (initialization.State == previous)
        {
            return;
        }

        if (initialization.State == TimberbornRuntimeInitializationState.Ready)
        {
            if (saved is not null) _runtime.AnnounceRestoredFire(saved);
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
                $"message={TimberbornQaCommandBridge.FormatToken(exception.Message)} " +
                $"details={TimberbornQaCommandBridge.FormatToken(exception.ToString())}");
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
            $"sample_block_objects={TimberbornQaCommandBridge.FormatToken(TimberbornEntityComponentCells.FormatSampleBlockObjectNames(blockObjects))}");
        TimberbornPausableBuildingBurnoutConsequenceApi buildingBurnoutApi =
            new(grid, _blockService);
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
        TimberbornRuntimeBindings bindings = new(
            BuildingBurnout: buildingBurnoutApi,
            BuildingBurnoutStimulus: buildingBurnoutApi,
            BurnDamageService: burnDamageService,
            // The legacy constructor repaints all native leftovers. Owned worlds apply
            // only their own charred presentation history.
            TreeBurn: new TimberbornLegacyTreeMutationGuard(_resources,
                _runtime.UsesOwnedInitialization
                    ? TimberbornTextureTreeBurnConsequenceApi.CreateOwned(_entityRegistry, _logSink)
                    : new TimberbornTextureTreeBurnConsequenceApi(_entityRegistry, _logSink)),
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
            InventoryAdjuster: new TimberbornQaInventoryAdjustmentApi(_entityRegistry),
            BlastRadius: new TimberbornExplosionServiceBlastRadiusApi(_explosionOutcomeGatherer, _explosionService),
            ExplosiveInfrastructure: new TimberbornDynamiteExplosiveInfrastructureTargetApi(grid, _blockService),
            DetonatorSafety: new TimberbornDetonatorFireSafetyTargetApi(grid, _blockService),
            TunnelFire: new TimberbornTunnelFireTargetApi(grid, _blockService),
            PathFire: new TimberbornPathInfrastructureFireTargetApi(grid, _blockService),
            PowerFire: new TimberbornPowerInfrastructureFireTargetApi(grid, _blockService),
            WaterFire: new TimberbornWaterInfrastructureFireTargetApi(grid, _blockService));
        if (_runtime.UsesOwnedInitialization)
        {
            _runtime.InitializeOwned(grid, _simulatorFactory as TimberbornComputeFireSimulatorFactory ??
                throw new NotSupportedException("Owned runtime requires the complete native compute factory."), bindings, _owned);
            return;
        }
        var providers = CreateLiveWorldCellSourceProviders().ToArray();
        TimberbornWorldCellImporter importer = new(providers);
        TimberbornWorldCellImportResult importResult = importer.Import(grid);
        TimberbornCellSource[] sources = importResult.Sources.ToArray();

        _logSink.Info(
            $"wildfire_timberborn_runtime_initialize_started width={grid.Width} height={grid.Height} depth={grid.Depth} {importResult.Summary.StatusToken}");
        _runtime.Initialize(grid, sources, importResult.MaterialFields, importResult.Summary, _simulatorFactory, bindings);
        _runtime.AttachNativeFireInputs(() => providers.SelectMany(provider => provider.Import(grid).Sources), changedIds =>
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
        });
    }

    private IEnumerable<ITimberbornWorldCellSourceProvider> CreateLiveWorldCellSourceProviders()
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

public sealed class TimberbornBuildingCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornBuildingAdapter _buildingAdapter = new();

    public TimberbornBuildingCellSourceProvider(EntityRegistry entityRegistry)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        TimberbornCellSource[] sources = TimberbornEntityComponentCells.ComponentBlockObjects<Building>(_entityRegistry)
            .Where(static building => !TimberbornEntityComponentCells.IsInfrastructureName(building.BlockObject.Name))
            .Where(static building => !building.Component.TryGetComponent(out Stockpile _))
            .SelectMany((building, buildingIndex) => TimberbornEntityComponentCells.OccupiedCoordinates(building.Component)
                .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                .Select(coordinates => _buildingAdapter.CreateBuildingSource(
                    coordinates.x,
                    coordinates.y,
                    coordinates.z,
                    building.BlockObject.Name,
                    checked((uint)buildingIndex + 1u))))
            .ToArray();

        return new TimberbornWorldCellImportProviderResult("buildings", sources);
    }
}

public sealed class TimberbornNaturalResourceCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornResourceAdapter _resourceAdapter = new();

    public TimberbornNaturalResourceCellSourceProvider(EntityRegistry entityRegistry)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        BlockObject[] blockObjects = TimberbornEntityComponentCells.BlockObjects(_entityRegistry).ToArray();
        TimberbornCellSource[] treeSources = blockObjects
            .Where(TimberbornEntityComponentCells.IsTreeFuelSource)
            .SelectMany((resource, resourceIndex) => TimberbornEntityComponentCells.OccupiedCoordinates(resource)
                .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                .Select(coordinates => _resourceAdapter.CreateTreeSource(
                    coordinates.x,
                    coordinates.y,
                    coordinates.z,
                    resource.Name,
                    checked((uint)resourceIndex + 1u))))
            .ToArray();
        TimberbornCellSource[] cropSources = blockObjects
            .Where(static resource => TimberbornEntityComponentCells.IsCropName(resource.Name))
            .SelectMany((resource, resourceIndex) => TimberbornEntityComponentCells.OccupiedCoordinates(resource)
                .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                .Select(coordinates => _resourceAdapter.CreateCropSource(
                    coordinates.x,
                    coordinates.y,
                    coordinates.z,
                    resource.Name,
                    checked((uint)resourceIndex + 1u))))
            .ToArray();
        TimberbornCellSource[] vegetationSources = blockObjects
            .Where(static resource => TimberbornEntityComponentCells.IsVegetationName(resource.Name))
            .SelectMany((resource, resourceIndex) => TimberbornEntityComponentCells.OccupiedCoordinates(resource)
                .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                .Select(coordinates => _resourceAdapter.CreateVegetationSource(
                    coordinates.x,
                    coordinates.y,
                    coordinates.z) with
                {
                    CompanionTargetId = checked((uint)resourceIndex + 1u),
                }))
            .ToArray();

        return new TimberbornWorldCellImportProviderResult("natural_resources", treeSources.Concat(cropSources).Concat(vegetationSources).ToArray());
    }
}

public sealed class TimberbornInfrastructureCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornBuildingAdapter _buildingAdapter = new();

    public TimberbornInfrastructureCellSourceProvider(EntityRegistry entityRegistry)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        TimberbornCellSource[] sources = TimberbornEntityComponentCells.BlockObjects(_entityRegistry)
            .Where(static blockObject => TimberbornEntityComponentCells.IsInfrastructureName(blockObject.Name))
            .SelectMany((blockObject, blockObjectIndex) => TimberbornEntityComponentCells.OccupiedCoordinates(blockObject)
                .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
                .Select(coordinates => _buildingAdapter.CreateNonBurnableSource(coordinates.x, coordinates.y, coordinates.z) with
                {
                    CompanionTargetId = checked((uint)blockObjectIndex + 1u),
                }))
            .ToArray();

        return new TimberbornWorldCellImportProviderResult("infrastructure", sources);
    }
}

public sealed class TimberbornWaterSourceCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly EntityRegistry _entityRegistry;
    private readonly TimberbornWaterAdapter _waterAdapter = new();

    public TimberbornWaterSourceCellSourceProvider(EntityRegistry entityRegistry)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        BlockObject[] blockObjects = TimberbornEntityComponentCells.BlockObjects(_entityRegistry).ToArray();
        TimberbornCellSource[] waterSources = blockObjects
            .Where(static source => TimberbornEntityComponentCells.IsWaterSourceName(source.Name))
            .SelectMany(TimberbornEntityComponentCells.OccupiedCoordinates)
            .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
            .Select(coordinates => _waterAdapter.CreateSource(coordinates.x, coordinates.y, coordinates.z, 3))
            .ToArray();
        TimberbornCellSource[] badwaterSources = blockObjects
            .Where(static source => TimberbornEntityComponentCells.IsBadwaterSourceName(source.Name))
            .SelectMany(TimberbornEntityComponentCells.OccupiedCoordinates)
            .Where(coordinates => TimberbornEntityComponentCells.IsInsideGrid(coordinates, grid))
            .Select(coordinates => _waterAdapter.CreateSource(
                coordinates.x,
                coordinates.y,
                coordinates.z,
                water: 3,
                isContaminated: true,
                isBadwater: true))
            .ToArray();

        return new TimberbornWorldCellImportProviderResult("water_sources", waterSources.Concat(badwaterSources).ToArray());
    }
}

public static class TimberbornEntityComponentCells
{
    private static readonly string[] CropNameTokens =
    {
        "Canola",
        "Carrot",
        "Cassava",
        "Cattail",
        "Coffee",
        "Corn",
        "Dandelion",
        "Eggplant",
        "Kohlrabi",
        "Potato",
        "Soybean",
        "Spadderdock",
        "Sunflower",
        "Wheat",
    };

    public static bool IsTreeName(string name)
    {
        return TimberbornNaturalResourceNameClassifier.IsTreeName(name);
    }

    public static bool IsTreeFuelSource(BlockObject blockObject)
    {
        return IsTreeName(blockObject.Name) && !HasActiveLeftoverModel(blockObject);
    }

    public static bool IsTreeStumpName(string name)
    {
        return TimberbornNaturalResourceNameClassifier.IsTreeStumpName(name);
    }

    public static bool IsCropName(string name)
    {
        return CropNameTokens.Any(token => name.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsVegetationName(string name)
    {
        return name.Contains("Blueberry", StringComparison.OrdinalIgnoreCase) &&
            !IsTreeName(name) &&
            !IsCropName(name);
    }

    public static bool IsInfrastructureName(string name)
    {
        return TimberbornInfrastructureNameClassifier.IsAnyInfrastructureName(name);
    }

    public static bool IsWaterSourceName(string name)
    {
        return (name.Contains("WaterSource", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Water Source", StringComparison.OrdinalIgnoreCase)) &&
            !IsBadwaterSourceName(name);
    }

    public static bool IsBadwaterSourceName(string name)
    {
        return name.Contains("BadwaterSource", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Badwater Source", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Badtide", StringComparison.OrdinalIgnoreCase);
    }

    public static int EntityCount(EntityRegistry entityRegistry)
    {
        return entityRegistry.Entities.Count;
    }

    public static IEnumerable<BlockObject> BlockObjects(EntityRegistry entityRegistry)
        => BlockObjectsIn(entityRegistry.Entities);

    internal static IEnumerable<BlockObject> BlockObjectsIn(IEnumerable<EntityComponent> entities)
    {
        return entities
            .Select(entity => TryGetComponent<BlockObject>(entity, out BlockObject blockObject)
                ? blockObject
                : null)
            .Where(static blockObject => blockObject is not null)!;
    }

    public static IEnumerable<T> ComponentsWithBlockObject<T>(EntityRegistry entityRegistry)
        where T : BaseComponent
    {
        return entityRegistry.Entities
            .Select(entity => TryGetComponent<T>(entity, out T component) &&
                TryGetComponent<BlockObject>(entity, out _)
                    ? component
                    : null)
            .Where(static component => component is not null)!;
    }

    public static IEnumerable<TimberbornEntityComponentBlockObject<T>> ComponentBlockObjects<T>(EntityRegistry entityRegistry)
        where T : BaseComponent
        => ComponentBlockObjectsIn<T>(entityRegistry.Entities);

    internal static IEnumerable<TimberbornEntityComponentBlockObject<T>> ComponentBlockObjectsIn<T>(IEnumerable<EntityComponent> entities)
        where T : BaseComponent
    {
        return entities
            .Select(entity => TryGetComponent<T>(entity, out T component) &&
                TryGetComponent<BlockObject>(entity, out BlockObject blockObject)
                    ? new TimberbornEntityComponentBlockObject<T>(component, blockObject)
                    : (TimberbornEntityComponentBlockObject<T>?)null)
            .Where(static component => component.HasValue)
            .Select(static component => component!.Value);
    }

    public static string FormatSampleBlockObjectNames(IEnumerable<BlockObject> blockObjects)
    {
        string[] names = blockObjects
            .Select(static blockObject => blockObject.Name)
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .Take(16)
            .ToArray();

        return names.Length == 0
            ? "none"
            : string.Join("|", names);
    }

    public static IEnumerable<Vector3Int> OccupiedCoordinates(BaseComponent component)
    {
        BlockObject blockObject = component.GetComponent<BlockObject>();
        return blockObject.PositionedBlocks.GetOccupiedCoordinates();
    }

    private static bool TryGetComponent<T>(BaseComponent component, out T result)
    {
        return component.TryGetComponent(out result);
    }

    private static readonly System.Reflection.FieldInfo? LeftoverField = FindLeftoverField(typeof(Cuttable));

    private static readonly Func<Cuttable, GameObject?>? ReadLeftover = CreateLeftoverReader();

    // Compile the existing field lookup once. Never retain a tree or model.
    private static Func<Cuttable, GameObject?>? CreateLeftoverReader()
    {
        if (LeftoverField is null) return null;
        try
        {
            var tree = Expression.Parameter(typeof(Cuttable));
            return Expression.Lambda<Func<Cuttable, GameObject?>>(
                Expression.Field(tree, LeftoverField), tree).Compile();
        }
        catch (Exception error) when (error is NotSupportedException or MemberAccessException)
        {
            return null; // Runtimes without compiled access keep using reflection.
        }
    }

    private static System.Reflection.FieldInfo? FindLeftoverField(Type type) =>
        type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .FirstOrDefault(static field =>
                field.Name.Contains("leftover", StringComparison.OrdinalIgnoreCase) &&
                typeof(GameObject).IsAssignableFrom(field.FieldType));

    internal static bool HasActiveLeftoverModel(BlockObject blockObject) =>
        blockObject.TryGetComponent(out Cuttable cuttable) && HasActiveCuttableLeftover(cuttable);

    internal static bool HasActiveCuttableLeftover(Cuttable cuttable)
    {
        // A harvest can swap the model or change its active flag at any tick.
        var type = cuttable.GetType();
        if (type == typeof(Cuttable) && ReadLeftover is not null)
        {
            var model = ReadLeftover(cuttable);
#if WILDFIRE_VERIFY_PROJECTION
            if (!ReferenceEquals(model, LeftoverField!.GetValue(cuttable)))
                throw new InvalidOperationException("Native leftover model lookup differs from reflection.");
#endif
            return model is not null && model.activeSelf;
        }
        var field = type == typeof(Cuttable) ? LeftoverField : FindLeftoverField(type);
        return field?.GetValue(cuttable) is GameObject leftoverModel && leftoverModel.activeSelf;
    }

    public static bool IsInsideGrid(Vector3Int coordinates, FireGrid grid)
    {
        return coordinates.x >= 0 &&
            coordinates.y >= 0 &&
            coordinates.z >= 0 &&
            coordinates.x < grid.Width &&
            coordinates.y < grid.Height &&
            coordinates.z < grid.Depth;
    }

    public readonly record struct TimberbornEntityComponentBlockObject<T>(T Component, BlockObject BlockObject)
        where T : BaseComponent;
}

public sealed class TimberbornPausableBuildingCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly IBlockService _blockService;
    private readonly MapSize _mapSize;
    private readonly ITerrainService _terrainService;
    private readonly TimberbornBuildingAdapter _buildingAdapter = new();

    public TimberbornPausableBuildingCellSourceProvider(
        IBlockService blockService,
        MapSize mapSize,
        ITerrainService terrainService)
    {
        _blockService = blockService ?? throw new ArgumentNullException(nameof(blockService));
        _mapSize = mapSize ?? throw new ArgumentNullException(nameof(mapSize));
        _terrainService = terrainService ?? throw new ArgumentNullException(nameof(terrainService));
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        TimberbornCellSource[] sources = EnumerateSurfaceCandidates(grid)
            .Where(cell => _blockService.GetObjectsWithComponentAt<PausableBuilding>(cell.Coordinates).Any())
            .Select(cell => _blockService.GetObjectsWithComponentAt<PausableBuilding>(cell.Coordinates)
                .Select(building => _buildingAdapter.CreateBuildingSource(
                    cell.X,
                    cell.Y,
                    cell.Z,
                    building.GetComponent<BlockObject>().Name,
                    checked((uint)cell.Index + 1u)))
                .First())
            .ToArray();

        return new TimberbornWorldCellImportProviderResult("buildings", sources);
    }

    private IEnumerable<BuildingImportCandidate> EnumerateSurfaceCandidates(FireGrid grid)
    {
        Vector2Int terrainSize2D = _mapSize.TerrainSize2D;
        Vector3Int terrainSize = _mapSize.TerrainSize;

        return Enumerable.Range(0, terrainSize2D.x)
            .SelectMany(x => Enumerable.Range(0, terrainSize2D.y)
                .SelectMany(y => _terrainService.GetAllHeightsInCell(new Vector2Int(x, y))))
            .Where(coordinates => IsInsideTerrain(coordinates, terrainSize))
            .SelectMany(coordinates => new[]
            {
                coordinates,
                new Vector3Int(coordinates.x, coordinates.y, coordinates.z + 1),
            })
            .Where(coordinates => IsInsideTerrain(coordinates, terrainSize))
            .Distinct()
            .Select(coordinates => new BuildingImportCandidate(
                grid.ToIndex(coordinates.x, coordinates.y, coordinates.z),
                coordinates,
                coordinates.x,
                coordinates.y,
                coordinates.z));
    }

    private static bool IsInsideTerrain(Vector3Int coordinates, Vector3Int terrainSize)
    {
        return coordinates.x >= 0 &&
            coordinates.y >= 0 &&
            coordinates.z >= 0 &&
            coordinates.x < terrainSize.x &&
            coordinates.y < terrainSize.y &&
            coordinates.z < terrainSize.z;
    }

    private readonly record struct BuildingImportCandidate(
        int Index,
        Vector3Int Coordinates,
        int X,
        int Y,
        int Z);
}

public sealed class TimberbornTerrainWorldCellSourceProvider : ITimberbornWorldCellSourceProvider
{
    private readonly TimberbornTerrainAdapter _terrainAdapter = new();
    private readonly MapSize _mapSize;
    private readonly ITerrainService _terrainService;
    private readonly ISoilMoistureService? _soilMoistureService;
    private readonly ISoilContaminationService? _soilContaminationService;
    private readonly MapIndexService? _mapIndexService;
    private readonly IThreadSafeColumnTerrainMap? _columns;

    public TimberbornTerrainWorldCellSourceProvider(MapSize mapSize, ITerrainService terrainService)
        : this(mapSize, terrainService, soilMoistureService: null, soilContaminationService: null, mapIndexService: null, columns: null)
    {
    }

    public TimberbornTerrainWorldCellSourceProvider(
        MapSize mapSize,
        ITerrainService terrainService,
        ISoilMoistureService? soilMoistureService,
        ISoilContaminationService? soilContaminationService,
        MapIndexService? mapIndexService, IThreadSafeColumnTerrainMap? columns)
    {
        _mapSize = mapSize ?? throw new ArgumentNullException(nameof(mapSize));
        _terrainService = terrainService ?? throw new ArgumentNullException(nameof(terrainService));
        _soilMoistureService = soilMoistureService;
        _soilContaminationService = soilContaminationService;
        _mapIndexService = mapIndexService;
        _columns = columns;
    }

    public TimberbornWorldCellImportProviderResult Import(FireGrid grid)
    {
        return new TimberbornWorldCellImportProviderResult(
            "terrain",
            CreateTerrainSources(_mapSize, _terrainService).ToArray());
    }

    public IEnumerable<TimberbornCellSource> CreateTerrainSources(MapSize mapSize, ITerrainService terrainService)
    {
        if (mapSize is null)
        {
            throw new ArgumentNullException(nameof(mapSize));
        }

        if (terrainService is null)
        {
            throw new ArgumentNullException(nameof(terrainService));
        }

        Vector2Int terrainSize2D = mapSize.TerrainSize2D;
        Vector3Int terrainSize = mapSize.TerrainSize;

        return Enumerable.Range(0, terrainSize2D.x)
            .SelectMany(x => Enumerable.Range(0, terrainSize2D.y)
                .SelectMany(y => terrainService.GetAllHeightsInCell(new Vector2Int(x, y))))
            .Where(coordinates => IsInsideTerrain(coordinates, terrainSize))
            .Select(CreateSurface);
    }

    private TimberbornCellSource CreateSurface(Vector3Int surface)
    {
        byte wetness = 0, contamination = 0;
        if (_mapIndexService is not null && _columns is not null)
        {
            int horizontal = _mapIndexService.CellToIndex(new Vector2Int(surface.x, surface.y));
            if (_columns.TryGetIndexAtCeiling(horizontal, surface.z, out int column))
            {
                if (_soilMoistureService is not null)
                    wetness = TimberbornTerrainAdapter.QuantizeSoilMoisture(_soilMoistureService.SoilMoisture(column));
                if (_soilContaminationService is not null)
                    contamination = TimberbornTerrainAdapter.QuantizeSoilContamination(
                        _soilContaminationService.Contamination(column), _soilContaminationService.SoilIsContaminated(surface));
            }
        }
        return _terrainAdapter.CreateSource(surface.x, surface.y, surface.z, isSolid: true,
            wetness: wetness, soilContamination: contamination);
    }

    private static bool IsInsideTerrain(Vector3Int coordinates, Vector3Int terrainSize)
    {
        return coordinates.x >= 0 &&
            coordinates.y >= 0 &&
            coordinates.z >= 0 &&
            coordinates.x < terrainSize.x &&
            coordinates.y < terrainSize.y &&
            coordinates.z < terrainSize.z;
    }
}
