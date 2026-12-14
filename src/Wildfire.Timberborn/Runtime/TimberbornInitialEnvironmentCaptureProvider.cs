using System.Runtime.CompilerServices;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Read on the native thread after service load/snapshot completion. Never forces a native tick.</summary>
public sealed class TimberbornInitialEnvironmentCaptureProvider
{
    private readonly ConditionalWeakTable<TimberbornInitialEnvironmentCapture, NativeRead> _reads = new();
    private (TimberbornInitialEnvironmentCapture Capture, List<uint> Solid)? _lastTerrain;
    private readonly int _captureThreadId = Environment.CurrentManagedThreadId;
    private readonly MapSize? _ownedMapSize;
    private readonly ITerrainService _terrain;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly ISoilMoistureService _moisture;
    private readonly ISoilContaminationService _contamination;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;

    public TimberbornInitialEnvironmentCaptureProvider(ITerrainService terrain, MapIndexService indices,
        IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture, ISoilContaminationService contamination,
        IThreadSafeWaterMap water, ITickableSingletonService ticks)
        : this(null, terrain, indices, columns, moisture, contamination, water, ticks) { }

    public static TimberbornInitialEnvironmentCaptureProvider ForOwnedWorld(MapSize mapSize, ITerrainService terrain,
        MapIndexService indices, IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture,
        ISoilContaminationService contamination, IThreadSafeWaterMap water, ITickableSingletonService ticks) =>
        new(mapSize ?? throw new ArgumentNullException(nameof(mapSize)), terrain, indices, columns, moisture, contamination, water, ticks);

    private TimberbornInitialEnvironmentCaptureProvider(MapSize? ownedMapSize, ITerrainService terrain, MapIndexService indices,
        IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture, ISoilContaminationService contamination,
        IThreadSafeWaterMap water, ITickableSingletonService ticks)
    {
        _ownedMapSize = ownedMapSize;
        _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
        _indices = indices ?? throw new ArgumentNullException(nameof(indices));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _moisture = moisture ?? throw new ArgumentNullException(nameof(moisture));
        _contamination = contamination ?? throw new ArgumentNullException(nameof(contamination));
        _water = water ?? throw new ArgumentNullException(nameof(water));
        _ticks = ticks ?? throw new ArgumentNullException(nameof(ticks));
    }

    public TimberbornInitialEnvironmentCapture Capture(FireGrid grid)
    {
        var domain = ReadSettledDomain(grid);
        int area = grid.Width * grid.Height;
        var solid = new List<uint>(area);
        var soil = new List<TimberbornSurfaceSoilSample>(area);
        var water = new List<TimberbornWaterColumnSample>(area);
        Read(grid, domain, solid.Add, soil.Add, water.Add);
        TimberbornInitialEnvironmentCapture capture;
        if (_lastTerrain is { } previous && previous.Capture.Grid == grid &&
            previous.Capture.OwnedDomain == domain && previous.Solid.SequenceEqual(solid))
        {
            capture = previous.Capture.RefreshFields(soil, water);
        }
        else
        {
            var cells = TerrainColumnBits.Expand(domain?.TerrainGrid ?? grid, solid);
            capture = domain is null ? new(grid, cells, soil, water) :
                TimberbornInitialEnvironmentCapture.ForOwnedDomain(domain, cells, soil, water);
        }
#if WILDFIRE_VERIFY_PROJECTION
        VerifyEnvironment(capture, soil, water);
#endif
        _lastTerrain = (capture, solid);
        // Keep the exact native iteration order only as long as its immutable capture lives.
        // Final validation compares raw facts without constructing another normalized world.
        _reads.Add(capture, new(domain, solid, soil, water));
        return capture;
    }

#if WILDFIRE_VERIFY_PROJECTION
    // Independent of the column packing, stride arithmetic and ordering shortcuts.
    private void VerifyEnvironment(TimberbornInitialEnvironmentCapture capture,
        List<TimberbornSurfaceSoilSample> soil, List<TimberbornWaterColumnSample> water)
    {
        var terrain = capture.OwnedDomain?.TerrainGrid ?? capture.Grid;
        var actual = capture.SolidVoxelIndices;
        int index = 0;
        for (int z = 0; z < terrain.Depth; z++)
        for (int y = 0; y < terrain.Height; y++)
        for (int x = 0; x < terrain.Width; x++)
        {
            int native = _indices.CoordinatesToIndex3D(new Vector3Int(x, y, z));
            if (_terrain.UnsafeCellIsTerrain(native) &&
                (index >= actual.Count || actual[index++] != terrain.ToIndex(x, y, z)))
                throw new InvalidOperationException("Packed terrain differs from the native voxel map.");
        }
        if (index != actual.Count || !capture.SoilSurfaces.SequenceEqual(soil.OrderBy(s => s.CellIndex)) ||
            !capture.WaterColumns.SequenceEqual(water.OrderBy(c => c.Y).ThenBy(c => c.X).ThenBy(c => c.Floor)))
            throw new InvalidOperationException("Captured environment differs from a full ordered reading.");
    }
#endif

    private void Read(FireGrid grid, TimberbornWorldDomain? domain, Action<uint> solid,
        Action<TimberbornSurfaceSoilSample> soil, Action<TimberbornWaterColumnSample> water)
    {
        int terrainDepth = domain?.TerrainGrid.Depth ?? grid.Depth;
        int verticalStride = _indices.VerticalStride;
        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            var xy = new Vector2Int(x, y);
            int horizontal = _indices.CellToIndex(xy);
            // CellToIndex includes the native map margin. Each higher voxel is one
            // native vertical stride away, independent of the fire grid's stride.
            for (int start = 0; start < terrainDepth; start += TerrainColumnBits.Width)
            {
                int end = Math.Min(terrainDepth, start + TerrainColumnBits.Width);
                uint word = 0;
                for (int z = start; z < end; z++)
                    if (_terrain.UnsafeCellIsTerrain(checked(horizontal + z * verticalStride)))
                        word |= 1u << (z - start);
                solid(word);
            }
            if (domain is not null) ReadOwnedSurfaces(domain, xy, horizontal, soil);
            else
                foreach (var surface in _terrain.GetAllHeightsInCell(xy))
                {
                    if (surface.x != x || surface.y != y) throw new InvalidOperationException("Native surface escaped its terrain column.");
                    int cell = grid.ToIndex(surface.x, surface.y, surface.z);
                    soil(ReadSurface(cell, horizontal, surface));
                }
            int count = _water.ColumnCount(horizontal);
            if (count < 0 || count > _water.MaxColumnCount) throw new InvalidOperationException("Native water columns are not settled.");
            var values = _water.WaterColumns;
            for (int ordinal = 0; ordinal < count; ordinal++)
            {
                int columnIndex = checked(ordinal * _indices.VerticalStride + horizontal);
                var column = values[columnIndex];
                water(new(x, y, column.Floor, column.Ceiling, column.WaterDepth, column.Contamination, column.Overflow));
            }
        }
        if (ReadSettledDomain(grid) != domain) throw new InvalidOperationException("Native world domain changed during environment capture.");
    }

    // The native height iterator stops below TerrainSize.z and omits a ceiling at that boundary.
    // Owned worlds have native air above it; enumerate the actual columns, never infer soil values.
    private void ReadOwnedSurfaces(TimberbornWorldDomain domain, Vector2Int xy, int horizontal,
        Action<TimberbornSurfaceSoilSample> soil)
    {
        if ((uint)horizontal >= (uint)_columns.ColumnCounts.AsSpan.Length)
            throw new InvalidOperationException("Native terrain column coordinate is outside its storage.");
        int count = _columns.GetColumnCount(horizontal);
        if (count < 0 || count > _columns.MaxColumnCount)
            throw new InvalidOperationException("Native terrain column count is not settled.");
        int previousCeiling = 0;
        for (int ordinal = 0; ordinal < count; ordinal++)
        {
            int index = checked(ordinal * _indices.VerticalStride + horizontal);
            if ((uint)index >= (uint)_columns.TerrainColumns.AsSpan.Length)
                throw new InvalidOperationException("Native terrain column index is outside its storage.");
            int floor = _columns.GetColumnFloor(index), ceiling = _columns.GetColumnCeiling(index);
            // Native LoadColumns starts with an empty base sentinel when z0 is air.
            // It has no supporting voxel and therefore contributes no soil surface.
            if (ordinal == 0 && floor == 0 && ceiling == 0) continue;
            if (floor < previousCeiling || ceiling <= floor || ceiling > domain.TerrainGrid.Depth || ceiling >= domain.WorldGrid.Depth)
                throw new InvalidOperationException($"Native terrain column ceiling is outside the owned soil domain: " +
                    $"x={xy.x} y={xy.y} ordinal={ordinal} floor={floor} ceiling={ceiling} " +
                    $"previousCeiling={previousCeiling} terrainDepth={domain.TerrainGrid.Depth} worldDepth={domain.WorldGrid.Depth}.");
            if (!_columns.TryGetIndexAtCeiling(horizontal, ceiling, out int resolved) || resolved != index)
                throw new InvalidOperationException("Native terrain column ceiling does not resolve its original index.");
            var surface = new Vector3Int(xy.x, xy.y, ceiling);
            soil(ReadSurface(domain.WorldGrid.ToIndex(xy.x, xy.y, ceiling), horizontal, surface));
            previousCeiling = ceiling;
        }
    }

    public void RequireUnchanged(TimberbornInitialEnvironmentCapture captured)
    {
        if (!_reads.TryGetValue(captured, out var before))
        {
            if (!captured.SameReadings(Capture(captured.Grid))) throw Changed();
            return;
        }
        int solid = 0, soil = 0, water = 0;
        var domain = ReadSettledDomain(captured.Grid);
        Read(captured.Grid, domain,
            word => { if (solid >= before.Solid.Count || before.Solid[solid++] != word) throw Changed(); },
            sample => { if (soil >= before.Soil.Count || before.Soil[soil++] != sample) throw Changed(); },
            column => { if (water >= before.Water.Count || before.Water[water++] != column) throw Changed(); });
        if (domain != before.Domain || solid != before.Solid.Count || soil != before.Soil.Count || water != before.Water.Count)
            throw Changed();
    }

    private static InvalidOperationException Changed() =>
        new("Native environment changed during initial world capture; no projection was published.");

    private sealed record NativeRead(TimberbornWorldDomain? Domain, List<uint> Solid,
        IReadOnlyList<TimberbornSurfaceSoilSample> Soil, IReadOnlyList<TimberbornWaterColumnSample> Water);

    private TimberbornSurfaceSoilSample ReadSurface(int cell, int horizontal, Vector3Int surface)
    {
        if (!_columns.TryGetIndexAtCeiling(horizontal, surface.z, out int columnIndex))
            throw new InvalidOperationException("Native soil surface has no settled terrain-column index.");
        return new(cell, _moisture.SoilMoisture(columnIndex), _contamination.Contamination(columnIndex),
            _moisture.SoilIsMoist(surface), _contamination.SoilIsContaminated(surface));
    }

    internal void RequireSettled(FireGrid grid) => ReadSettledDomain(grid);

    private TimberbornWorldDomain? ReadSettledDomain(FireGrid grid)
    {
        if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0) throw new ArgumentOutOfRangeException(nameof(grid));
        _ = checked(grid.Width * grid.Height * grid.Depth);
        var domain = _ownedMapSize is null ? null : TimberbornNativeWorldDomain.Read(_ownedMapSize);
        if (domain is not null && domain.WorldGrid != grid)
            throw new NotSupportedException("Saved or requested owned grid does not match the native total world domain.");
        var terrain = domain?.TerrainGrid ?? grid;
        var size = new Vector3Int(terrain.Width, terrain.Height, terrain.Depth);
        if (Environment.CurrentManagedThreadId != _captureThreadId || _ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished || _terrain.Size != size ||
            _indices.TerrainSize != size || _indices.VerticalStride <= 0)
            throw new InvalidOperationException("Native environment must be captured after service load and parallel tick completion.");
        return domain;
    }
}
