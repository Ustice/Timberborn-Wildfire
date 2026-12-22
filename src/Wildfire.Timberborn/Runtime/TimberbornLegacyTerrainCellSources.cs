using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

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
