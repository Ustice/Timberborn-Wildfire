using Timberborn.TemplateSystem;
using Timberborn.BlockSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native capture and exact-entity effects for a normal owned runtime.</summary>
public sealed class TimberbornOwnedRuntimeDependencies
{
    private readonly MapSize _map;
    private readonly ITickableSingletonService _ticks;
    private readonly EntityRegistry _entities;
    private readonly EntityService _entityService;
    private readonly CharacterPopulation _population;
    internal TimberbornInitialWorldProjectionProvider Capture { get; }
    internal IThreadSafeWaterMap Water { get; }
    internal BrushRemoval Brush { get; }
    internal FireGrid Grid => TimberbornNativeWorldDomain.Read(_map).WorldGrid;

    public TimberbornOwnedRuntimeDependencies(MapSize map, EntityRegistry entities, EntityService entityService,
        TerrainMap voxels, ITerrainService terrain, MapIndexService indices, IThreadSafeColumnTerrainMap columns,
        ISoilMoistureService moisture, ISoilContaminationService contamination, IThreadSafeWaterMap water,
        ITickableSingletonService ticks, NativeResourceCoordinator resources, CharacterPopulation population)
    {
        _map = map; _ticks = ticks; _entities = entities; _entityService = entityService;
        _population = population;
        Water = water;
        Brush = BrushRemoval.ForSettlement(entities, entityService);
        Capture = new(entities, TimberbornInitialEnvironmentCaptureProvider.ForOwnedWorld(
            map, voxels, terrain, indices, columns, moisture, contamination, water, ticks), resources);
    }

    internal IEnumerable<(int, Guid)> GroundPaths(FireGrid grid)
    {
        foreach (var entity in _entities.Entities)
        {
            if (entity.GetComponent<TemplateSpec>()?.TemplateName != "Path") continue;
            var block = entity.GetComponent<BlockObject>();
            if (!block.Positioned || block.IsPreview || !block.IsFinished) continue;
            var p = block.Coordinates;
            if (TimberbornEntityComponentCells.IsInsideGrid(p, grid))
                yield return (grid.ToIndex(p.x, p.y, p.z), entity.EntityId);
        }
    }

    internal bool SettleLoadedWorld()
    {
        if (_ticks.IsStartingParallelTick) return false;
        // Complete already scheduled native work, as native save does. This schedules no tick
        // and permits a paused loaded world to initialize without player simulation advance.
        if (!_ticks.ParalleTicklIsFinished) _ticks.ForceFinishParallelTick();
        return !_ticks.IsStartingParallelTick && _ticks.ParalleTicklIsFinished;
    }

    internal (TimberbornOwnedNativeEffects Effects, TimberbornOwnedPresentationApi Presentation,
        TimberbornOwnedStructureClosureApi Structures) CreateEffects(ITimberbornStoredGoodHazardConsequenceSink hazards,
        ITimberbornFireLogSink log, TimberbornRuntimeBurnedTextureDeriver textures, Action<Wildfire.Core.OilFlare> flare)
    {
        var trees = TimberbornTextureTreeBurnConsequenceApi.CreateForSettlement(_entities, _population, log, textures);
        var crops = new TimberbornTextureCropBurnConsequenceApi(_entities, _entityService, log, textures, _population);
        return (new(new TimberbornOwnedBodyLiveness(_entities), trees, crops,
            new TimberbornOwnedStorageInventoryApi(_entities), hazards) { Flare = flare }, new(trees, crops), new(_entities));
    }
}
