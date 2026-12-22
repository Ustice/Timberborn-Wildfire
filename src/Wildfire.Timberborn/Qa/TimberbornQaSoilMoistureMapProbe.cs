using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Qa;

public interface ITimberbornQaSoilMoistureMapProbe
{
    TimberbornQaSoilMoistureRangeResult ScanSoilMoistureRange();
}

public sealed record TimberbornQaSoilMoistureRangeResult(
    int SampleCount,
    int SkippedCount,
    int MoistCellCount,
    float? Min,
    float? Max,
    float? Average,
    int MinX,
    int MinY,
    int MinZ,
    int MaxX,
    int MaxY,
    int MaxZ);

public sealed class NullTimberbornQaSoilMoistureMapProbe : ITimberbornQaSoilMoistureMapProbe
{
    public static readonly NullTimberbornQaSoilMoistureMapProbe Instance = new();

    private NullTimberbornQaSoilMoistureMapProbe()
    {
    }

    public TimberbornQaSoilMoistureRangeResult ScanSoilMoistureRange()
    {
        throw new InvalidOperationException("QA soil moisture range command is unavailable.");
    }
}

public sealed class TimberbornQaSoilMoistureMapProbe : ITimberbornQaSoilMoistureMapProbe
{
    private readonly MapSize _mapSize;
    private readonly ITerrainService _terrainService;
    private readonly ISoilMoistureService _soilMoistureService;
    private readonly MapIndexService _mapIndexService;
    private readonly IThreadSafeColumnTerrainMap _columns;

    public TimberbornQaSoilMoistureMapProbe(
        MapSize mapSize,
        ITerrainService terrainService,
        ISoilMoistureService soilMoistureService,
        MapIndexService mapIndexService, IThreadSafeColumnTerrainMap columns)
    {
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _mapSize = mapSize ?? throw new ArgumentNullException(nameof(mapSize));
        _terrainService = terrainService ?? throw new ArgumentNullException(nameof(terrainService));
        _soilMoistureService = soilMoistureService ?? throw new ArgumentNullException(nameof(soilMoistureService));
        _mapIndexService = mapIndexService ?? throw new ArgumentNullException(nameof(mapIndexService));
    }

    public TimberbornQaSoilMoistureRangeResult ScanSoilMoistureRange()
    {
        Vector2Int terrainSize2D = _mapSize.TerrainSize2D;
        Vector3Int terrainSize = _mapSize.TerrainSize;
        TimberbornQaSoilMoistureSample[] samples = Enumerable.Range(0, terrainSize2D.x)
            .SelectMany(x => Enumerable.Range(0, terrainSize2D.y)
                .SelectMany(y => _terrainService.GetAllHeightsInCell(new Vector2Int(x, y))))
            .Where(coordinates => IsInsideTerrain(coordinates, terrainSize))
            .Select(ReadSample)
            .ToArray();
        TimberbornQaSoilMoistureSample[] validSamples = samples
            .Where(static sample => sample.IsValid)
            .ToArray();

        if (validSamples.Length == 0)
        {
            return new TimberbornQaSoilMoistureRangeResult(
                SampleCount: 0,
                SkippedCount: samples.Length,
                MoistCellCount: 0,
                Min: null,
                Max: null,
                Average: null,
                MinX: -1,
                MinY: -1,
                MinZ: -1,
                MaxX: -1,
                MaxY: -1,
                MaxZ: -1);
        }

        TimberbornQaSoilMoistureSample min = validSamples
            .OrderBy(static sample => sample.Moisture)
            .First();
        TimberbornQaSoilMoistureSample max = validSamples
            .OrderByDescending(static sample => sample.Moisture)
            .First();

        return new TimberbornQaSoilMoistureRangeResult(
            SampleCount: validSamples.Length,
            SkippedCount: samples.Length - validSamples.Length,
            MoistCellCount: validSamples.Count(static sample => sample.IsMoist),
            Min: min.Moisture,
            Max: max.Moisture,
            Average: validSamples.Average(static sample => sample.Moisture),
            MinX: min.Coordinates.x,
            MinY: min.Coordinates.y,
            MinZ: min.Coordinates.z,
            MaxX: max.Coordinates.x,
            MaxY: max.Coordinates.y,
            MaxZ: max.Coordinates.z);
    }

    private TimberbornQaSoilMoistureSample ReadSample(Vector3Int coordinates)
    {
        try
        {
            int horizontal = _mapIndexService.CellToIndex(new Vector2Int(coordinates.x, coordinates.y));
            if (!_columns.TryGetIndexAtCeiling(horizontal, coordinates.z, out int index))
                return new(coordinates, 0f, IsMoist: false, IsValid: false);
            return new TimberbornQaSoilMoistureSample(
                coordinates,
                _soilMoistureService.SoilMoisture(index),
                _soilMoistureService.SoilIsMoist(coordinates),
                IsValid: true);
        }
        catch
        {
            return new TimberbornQaSoilMoistureSample(coordinates, 0f, IsMoist: false, IsValid: false);
        }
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

    private readonly record struct TimberbornQaSoilMoistureSample(
        Vector3Int Coordinates,
        float Moisture,
        bool IsMoist,
        bool IsValid);
}
