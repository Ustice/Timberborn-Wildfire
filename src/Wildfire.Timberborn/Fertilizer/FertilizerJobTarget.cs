using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BuildingsNavigation;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Growing;
using Timberborn.MapIndexSystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using Timberborn.TerrainSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Fertilizer;

// The workplace chooses a seedbed or an existing plant before claiming
// the order. The executor checks that site against the live world.
internal readonly struct FertilizerSite
{
    internal int Cell { get; }
    internal BlockObject? Plant { get; }
    internal PlantingTrip? Sowing { get; }

    internal FertilizerSite(int cell, BlockObject plant) => (Cell, Plant, Sowing) = (cell, plant, null);
    internal FertilizerSite(int cell, PlantingTrip sowing) => (Cell, Plant, Sowing) = (cell, null, sowing);
}

internal sealed record FertilizerJobTarget(Workplace Employer, BlockObject? Plant, PlantingTrip? Sowing,
    Vector3Int Placement, Vector3Int Ground, Vector3 Standing, FireGrid Grid, int CellIndex, FertilizerOrders.Lease Order, PositionDestination? TreeApproach)
{
    // Repainting a legacy order changes the next trip's soil limit. Keep the
    // limit this worker accepted even if the mark changes during the walk.
    internal byte Limit { get; } = Order.Limit;

    internal static bool TryCreate(Workplace employer, FertilizerSite site, FertilizerOrders.Lease order,
        FireFieldObservation observation, MapIndexService indices, IThreadSafeColumnTerrainMap columns,
        out FertilizerJobTarget target)
    {
        target = null!;
        var plant = site.Plant;
        var sowing = site.Sowing;
        if (sowing is null && !plant) return false;
        var grid = new FireGrid(observation.Width, observation.Height, observation.Depth);
        var ground = sowing?.Ground ?? plant!.CoordinatesAtBaseZ;
        if ((uint)ground.x >= grid.Width || (uint)ground.y >= grid.Height || (uint)ground.z >= grid.Depth)
            return false;
        bool tree = plant?.GetComponent<TreeComponent>() is not null;
        var approach = tree ? ReadTreeApproach(plant!) : null;
        if (tree && approach is null) return false;
        target = new(employer, plant, sowing, plant?.Coordinates ?? ground, ground, CoordinateSystem.GridToWorldCentered(ground),
            grid, grid.ToIndex(ground.x, ground.y, ground.z), order, approach);
        return target.IsCurrent(indices, columns);
    }

    internal bool IsCurrent(MapIndexService indices, IThreadSafeColumnTerrainMap columns)
    {
        if (!Live(Employer) || !Employer.Enabled || Employer.GetComponent<BlockObject>() is not { IsFinished: true } ||
            Employer.GetComponent<BuildingTerrainRange>() is not { } range || !range.GetRange().Contains(Ground) ||
            !columns.TryGetIndexAtCeiling(indices.CellToIndex(new Vector2Int(Ground.x, Ground.y)), Ground.z, out _))
            return false;
        if (Sowing is not null) return Sowing.Current;
        if (Plant is null || !Live(Plant) || !Plant.Positioned || !Plant.AddedToService || Plant.Coordinates != Placement ||
            Plant.CoordinatesAtBaseZ != Ground)
            return false;
        bool tree = Plant.GetComponent<TreeComponent>() is not null;
        if (tree != (TreeApproach is not null) || (tree && !ReferenceEquals(TreeApproach, ReadTreeApproach(Plant))))
            return false;
        var plantable = Plant.GetComponent<PlantableSpec>();
        var living = Plant.GetComponent<LivingNaturalResource>();
        var dying = Plant.GetComponent<DyingNaturalResource>();
        var growable = Plant.GetComponent<Growable>();
        var planter = Employer.GetComponent<PlanterBuilding>();
        return Plant.GetComponent<Plantable>() is not null && living is not null && !living.IsDead && dying?.IsDying != true &&
            growable is not null && growable.GrowthInProgress && plantable is not null && planter is not null &&
            planter.CanPlant(plantable.TemplateName);
    }

    private static PositionDestination? ReadTreeApproach(BlockObject plant)
    {
        var strategy = plant.GetComponent<TreeRemoveYieldStrategy>();
        if (strategy is null || !Live(strategy) ||
            !ReferenceEquals(strategy.GetComponent<EntityComponent>(), plant.GetComponent<EntityComponent>())) return null;
        var reacher = strategy.Reacher;
        if (reacher is null || !Live(reacher) ||
            !ReferenceEquals(reacher.GetComponent<EntityComponent>(), plant.GetComponent<EntityComponent>())) return null;
        return reacher.Destination as PositionDestination;
    }

    internal bool Matches(FireFieldObservation observation) =>
        observation.Width == Grid.Width && observation.Height == Grid.Height && observation.Depth == Grid.Depth;

    internal static bool Live(BaseComponent component)
    {
        if (!component) return false;
        var entity = component.GetComponent<EntityComponent>();
        return entity is not null && entity.Initialized && !entity.Deleted;
    }
}
