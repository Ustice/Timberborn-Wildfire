using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.Stockpiles;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Legacy FireSim imports assign companion IDs by position within each resource
// category. Preserve the order of entities within a category and of its cells.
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
