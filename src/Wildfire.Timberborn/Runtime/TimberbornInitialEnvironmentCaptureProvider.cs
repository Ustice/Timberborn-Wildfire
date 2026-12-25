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
public sealed partial class TimberbornInitialEnvironmentCaptureProvider
{
    private readonly ConditionalWeakTable<TimberbornInitialEnvironmentCapture, NativeRead> _reads = new();
    private (TimberbornInitialEnvironmentCapture Capture, List<uint> Solid)? _lastTerrain;
    private TimberbornTerrainChanges? _changes;
    private List<TimberbornSurfaceSoilSample>? _availableSoil;
    private List<TimberbornWaterColumnSample>? _availableWater;
    private bool _terrainVerified;
    private NativeSoilLayout? _soilLayout;
    internal bool ReusedSurfaceIndices { get; private set; }
    private VerifiedTerrainVoxels? _verifiedVoxels;
    internal bool ComparedVoxelImage { get; private set; }
    internal bool ReusedSoilGeometry { get; private set; }
    internal bool ReusedWaterGeometry { get; private set; }
    internal int TerrainColumnsRead { get; private set; }
    private readonly int _captureThreadId = Environment.CurrentManagedThreadId;
    private readonly MapSize? _ownedMapSize;
    private readonly ITerrainService _terrain;
    private readonly TerrainMap? _voxels;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly ISoilMoistureService _moisture;
    private readonly bool _indexedSoil;
    private readonly bool _reviewedFields;
    private readonly ISoilContaminationService _contamination;
    private readonly IThreadSafeWaterMap _water;
    private readonly ITickableSingletonService _ticks;

    public TimberbornInitialEnvironmentCaptureProvider(ITerrainService terrain, MapIndexService indices,
        IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture, ISoilContaminationService contamination,
        IThreadSafeWaterMap water, ITickableSingletonService ticks)
        : this(null, null, terrain, indices, columns, moisture, contamination, water, ticks) { }

    public static TimberbornInitialEnvironmentCaptureProvider ForOwnedWorld(MapSize mapSize, TerrainMap voxels, ITerrainService terrain,
        MapIndexService indices, IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture,
        ISoilContaminationService contamination, IThreadSafeWaterMap water, ITickableSingletonService ticks) =>
        new(mapSize ?? throw new ArgumentNullException(nameof(mapSize)), voxels, terrain, indices, columns,
            moisture, contamination, water, ticks);

    private TimberbornInitialEnvironmentCaptureProvider(MapSize? ownedMapSize, TerrainMap? voxels,
        ITerrainService terrain, MapIndexService indices, IThreadSafeColumnTerrainMap columns,
        ISoilMoistureService moisture, ISoilContaminationService contamination, IThreadSafeWaterMap water,
        ITickableSingletonService ticks)
    {
        _ownedMapSize = ownedMapSize;
        _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
        // Timberborn's stock service forwards each voxel read to its singleton map.
        // A replacement service may project a different world. Keep its own reader.
        if (terrain.GetType() == typeof(TerrainMap).Assembly.GetType("Timberborn.TerrainSystem.TerrainService"))
            _voxels = voxels;
        _indices = indices ?? throw new ArgumentNullException(nameof(indices));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _moisture = moisture ?? throw new ArgumentNullException(nameof(moisture));
        _contamination = contamination ?? throw new ArgumentNullException(nameof(contamination));
        _indexedSoil = moisture.GetType() == typeof(ISoilMoistureService).Assembly.GetType("Timberborn.SoilMoistureSystem.SoilMoistureService")
            && contamination.GetType() == typeof(ISoilContaminationService).Assembly.GetType("Timberborn.SoilContaminationSystem.SoilContaminationService");
        _water = water ?? throw new ArgumentNullException(nameof(water));
        _ticks = ticks ?? throw new ArgumentNullException(nameof(ticks));
        _reviewedFields = ownedMapSize is not null && _indexedSoil && Environment.ProcessorCount > 1 &&
            indices.GetType() == typeof(MapIndexService)
            && ticks.GetType() == typeof(ITickableSingletonService).Assembly.GetType("Timberborn.TickSystem.TickableSingletonService")
            && water.GetType() == typeof(IThreadSafeWaterMap).Assembly.GetType("Timberborn.WaterSystem.ThreadSafeWaterMap")
            && SettledFieldWorker.SupportsInstalledBuild();
    }

    // A stopped listener still permits a full audit of the current world.
    // Only world release invalidates even an unfinished read of the same grid.
    internal void ReleaseWorld()
    {
        _lastTerrain = null;
        _availableSoil = null;
        _availableWater = null;
        TrackTerrain(false);
    }

    internal void TrackTerrain(bool enabled)
    {
        _terrainVerified = false;
        _changes?.Dispose();
        _changes = enabled ? new(_terrain) : null;
        _soilLayout = enabled && _ownedMapSize is not null && _indexedSoil &&
            _columns.GetType() == typeof(IThreadSafeColumnTerrainMap).Assembly.GetType("Timberborn.TerrainSystem.ThreadSafeColumnTerrainMap")
            ? new() : null;
        _verifiedVoxels = enabled && _voxels is not null ? new() : null;
    }

    // Formation, restore and independent save reads always walk every column.
    // Their final audit can still provide the baseline for the next live tick.
    internal TimberbornInitialEnvironmentCapture CaptureFullTerrain(FireGrid grid)
    {
        _terrainVerified = false;
        return Capture(grid);
    }

    private List<uint>? TryRefreshTerrain(FireGrid grid, TimberbornWorldDomain? domain)
    {
        bool verified = _terrainVerified;
        _terrainVerified = false;
        if (_changes is null) return null;
        var edited = _changes.Drain();
        if (!verified || _lastTerrain is not { } previous || previous.Capture.Grid != grid ||
            previous.Capture.OwnedDomain != domain) return null;
        TerrainColumnsRead = edited.Length;
        if (edited.Length == 0) return previous.Solid;
        int depth = domain?.TerrainGrid.Depth ?? grid.Depth;
        int words = 1 + (depth - 1) / TerrainColumnBits.Width;
        var result = new List<uint>(previous.Solid);
        foreach (var xy in edited)
        {
            if ((uint)xy.x >= grid.Width || (uint)xy.y >= grid.Height) return null;
            int offset = (xy.x + xy.y * grid.Width) * words;
            int horizontal = _indices.CellToIndex(xy);
            for (int i = 0; i < words; i++)
                result[offset + i] = ReadWord(horizontal, i * TerrainColumnBits.Width, depth);
        }
        return result;
    }

    public TimberbornInitialEnvironmentCapture Capture(FireGrid grid) => CaptureAlongside(grid, null, null);

    partial void ResetFieldTiming();
    partial void BeginFieldRead();
    partial void EndFieldRead();

    // The callback stays on the owner thread and runs exactly once, even
    // when the fast reader finds a changed water site and falls back.
    internal TimberbornInitialEnvironmentCapture CaptureAlongside(FireGrid grid, Action? checkBodies,
        TimberbornFloodContact? preview)
    {
        ResetFieldTiming();
        var capture = ReadEnvironment(grid, ref checkBodies, preview);
        checkBodies?.Invoke();
        return capture;
    }

    private TimberbornInitialEnvironmentCapture? RefreshFields(TimberbornInitialEnvironmentCapture previous,
        NativeSoilLayout layout, ref Action? checkBodies, TimberbornFloodContact? preview)
    {
        TimberbornInitialEnvironmentCapture? Read() =>
            previous.RefreshLiveFields(layout.Surfaces, _moisture, _contamination, _indices, _water, _reviewedFields);
        if (checkBodies is null || !_reviewedFields) return Read();

        // Stock moisture and contamination read settled arrays by index.
        // The water map exposes read-only columns. Nothing can advance the
        // next native tick or mutate the surface list before this join.
        TimberbornInitialEnvironmentCapture? ReadAndPlan()
        {
            BeginFieldRead();
            var environment = Read();
            if (environment is not null) preview?.Prepare(environment);
            EndFieldRead();
            return environment;
        }
        var result = SettledFieldWorker.ReadAlongside(ReadAndPlan, checkBodies);
        checkBodies = null;
        return result;
    }

    private TimberbornInitialEnvironmentCapture ReadEnvironment(FireGrid grid, ref Action? checkBodies,
        TimberbornFloodContact? preview)
    {
        var domain = ReadSettledDomain(grid);
        int area = grid.Width * grid.Height;
        var refreshed = TryRefreshTerrain(grid, domain);
        var solid = refreshed ?? new List<uint>(area);
        if (refreshed is null) TerrainColumnsRead = area;
        ReusedSurfaceIndices = _soilLayout?.MatchOrBegin(solid, _indices, _columns) == true;
        if (ReusedSurfaceIndices && _soilLayout is { } layout &&
            _lastTerrain is { } prior && ReferenceEquals(prior.Solid, solid) &&
            RefreshFields(prior.Capture, layout, ref checkBodies, preview) is { } direct)
        {
            if (ReadSettledDomain(grid) != domain) throw Changed();
            ReusedSoilGeometry = ReusedWaterGeometry = true;
#if WILDFIRE_VERIFY_PROJECTION
            var rawSoil = new List<TimberbornSurfaceSoilSample>();
            var rawWater = new List<TimberbornWaterColumnSample>();
            Read(grid, domain, solid, null, rawSoil.Add, rawWater.Add);
            VerifyEnvironment(direct, rawSoil, rawWater);
#endif
            _lastTerrain = (direct, solid);
            _reads.Add(direct, new(domain, solid, direct.NativeSoilOrder, direct.WaterColumns));
            return direct;
        }
        var soil = _availableSoil ?? new List<TimberbornSurfaceSoilSample>(area);
        var water = _availableWater ?? new List<TimberbornWaterColumnSample>(area);
        _availableSoil = null;
        _availableWater = null;
        Read(grid, domain, solid, refreshed is null ? solid.Add : null, soil.Add, water.Add, _soilLayout);
        TimberbornInitialEnvironmentCapture capture;
        if (_lastTerrain is { } previous && previous.Capture.Grid == grid &&
            previous.Capture.OwnedDomain == domain && (ReferenceEquals(previous.Solid, solid) || previous.Solid.SequenceEqual(solid)))
        {
            capture = previous.Capture.RefreshFields(soil, water);
        }
        else
        {
            capture = domain is null ? new(grid, TerrainColumnBits.Expand(grid, solid), soil, water) :
                TimberbornInitialEnvironmentCapture.FromColumns(domain, solid, soil, water);
        }
#if WILDFIRE_VERIFY_PROJECTION
        if (ReusedSurfaceIndices)
        {
            int next = 0;
            Read(grid, domain, solid, null, sample =>
            {
                if (next >= soil.Count || sample != soil[next++])
                    throw new InvalidOperationException("Cached surface differs from a fresh native read.");
            }, _ => { });
            if (next != soil.Count) throw new InvalidOperationException("Cached surface count changed.");
        }
        VerifyEnvironment(capture, soil, water);
        if (domain is not null && refreshed is not null && TerrainColumnsRead > 0)
            Debug.Log($"wildfire_terrain_refresh_verified columns={TerrainColumnsRead} area={area}");
#endif
        ReusedSoilGeometry = _lastTerrain is { } priorSoil && capture.SharesSoilGeometry(priorSoil.Capture);
        ReusedWaterGeometry = _lastTerrain is { } priorWater && capture.SharesWaterGeometry(priorWater.Capture);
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

    // CellToIndex includes the native map margin. Higher voxels use the native vertical stride.
    private uint ReadWord(int horizontal, int start, int depth)
    {
        int stride = _indices.VerticalStride;
        int end = Math.Min(depth, start + TerrainColumnBits.Width);
        uint word = 0;
        if (_voxels is { } map)
        {
            // Keep the concrete getter in the inner loop so Mono can inline it.
            for (int z = start; z < end; z++)
                if (map.UnsafeIsTerrainVoxel(checked(horizontal + z * stride)))
                    word |= 1u << (z - start);
        }
        else
        {
            for (int z = start; z < end; z++)
                if (_terrain.UnsafeCellIsTerrain(checked(horizontal + z * stride)))
                    word |= 1u << (z - start);
        }
        return word;
    }

    private void Read(FireGrid grid, TimberbornWorldDomain? domain, List<uint> terrain, Action<uint>? solid,
        Action<TimberbornSurfaceSoilSample> soil, Action<TimberbornWaterColumnSample> water,
        NativeSoilLayout? layout = null)
    {
        // An independent audit always walks the current native columns.
        bool reuse = layout is not null && ReusedSurfaceIndices;
        if (reuse)
        {
            foreach (var (cell, index) in layout!.Surfaces)
                soil(ReadIndexedSurface(cell, index));
        }
        int terrainDepth = domain?.TerrainGrid.Depth ?? grid.Depth;
        var values = _water.WaterColumns.AsSpan;
        int maxWater = _water.MaxColumnCount;
        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            var xy = new Vector2Int(x, y);
            int horizontal = _indices.CellToIndex(xy);
            if (solid is not null)
                for (int start = 0; start < terrainDepth; start += TerrainColumnBits.Width)
                    solid(ReadWord(horizontal, start, terrainDepth));
            if (domain is not null)
            {
                if (!reuse) ReadOwnedSurfaces(domain, xy, horizontal, terrain, soil, layout);
            }
            else
                foreach (var surface in _terrain.GetAllHeightsInCell(xy))
                {
                    if (surface.x != x || surface.y != y) throw new InvalidOperationException("Native surface escaped its terrain column.");
                    int cell = grid.ToIndex(surface.x, surface.y, surface.z);
                    soil(ReadSurface(cell, horizontal, surface));
                }
            int count = _water.ColumnCount(horizontal);
            if (count < 0 || count > maxWater) throw new InvalidOperationException("Native water columns are not settled.");
            for (int ordinal = 0; ordinal < count; ordinal++)
            {
                int columnIndex = checked(ordinal * _indices.VerticalStride + horizontal);
                var column = values[columnIndex];
                // Reloading a crater mid-expansion leaves cleared slots inside
                // ColumnCount. Only a completely empty slot has no liquid facts.
                if (column.Floor == 0 && column.Ceiling == 0 && column.WaterDepth == 0 &&
                    column.Contamination == 0 && column.Overflow == 0) continue;
                water(new(x, y, column.Floor, column.Ceiling, column.WaterDepth, column.Contamination, column.Overflow));
            }
        }
        if (ReadSettledDomain(grid) != domain) throw new InvalidOperationException("Native world domain changed during environment capture.");
        layout?.Complete(terrain);
    }

    // The native height iterator stops below TerrainSize.z and omits a ceiling at that boundary.
    // Owned worlds have native air above it; enumerate the actual columns, never infer soil values.
    private void ReadOwnedSurfaces(TimberbornWorldDomain domain, Vector2Int xy, int horizontal, List<uint> terrain,
        Action<TimberbornSurfaceSoilSample> soil, NativeSoilLayout? layout)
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
            previousCeiling = ceiling;
            // Multi-level excavation can publish soil for a ledge already removed
            // from the voxel map. Never move that sample to another elevation.
            // Read all soil columns again next step, even when terrain is cached.
            if (!TerrainColumnBits.IsSurface(domain.TerrainGrid, terrain, xy.x, xy.y, ceiling))
            {
#if WILDFIRE_VERIFY_PROJECTION
                Debug.Log($"wildfire_soil_pending x={xy.x} y={xy.y} ceiling={ceiling}");
#endif
                continue;
            }
            var surface = new Vector3Int(xy.x, xy.y, ceiling);
            int cell = domain.WorldGrid.ToIndex(xy.x, xy.y, ceiling);
            var sample = ReadResolvedSurface(cell, index, surface);
#if WILDFIRE_VERIFY_PROJECTION
            if (sample != ReadSurface(cell, horizontal, surface))
                throw new InvalidOperationException("Indexed soil differs from the native coordinate queries.");
#endif
            layout?.Surfaces.Add((cell, index));
            soil(sample);
        }
    }

    // Soil and liquid were just sampled inside the same settled call. Terrain
    // alone may be reused from prior ticks. Audit every voxel, including edits
    // that failed to send a native height notification.
    internal void VerifyCachedTerrain(TimberbornInitialEnvironmentCapture captured)
    {
        _terrainVerified = false;
        var grid = captured.Grid;
        if (!_reads.TryGetValue(captured, out var before) || _lastTerrain is not { } latest ||
            !ReferenceEquals(latest.Capture, captured) || ReadSettledDomain(grid) != before.Domain) throw Changed();
        ComparedVoxelImage = _voxels is not null && _verifiedVoxels is not null &&
            _verifiedVoxels.MatchesOrStage(_voxels, before.Solid, _indices.Stride, _indices.VerticalStride);
        if (!ComparedVoxelImage) VerifyTerrainWords(grid, before);
        if (ReadSettledDomain(grid) != before.Domain) throw Changed();
        _verifiedVoxels?.Confirm(before.Solid);
        _terrainVerified = true;
    }

    private void VerifyTerrainWords(FireGrid grid, NativeRead before)
    {
        int depth = before.Domain?.TerrainGrid.Depth ?? grid.Depth;
        int offset = 0;
        for (int y = 0; y < grid.Height; y++)
        for (int x = 0; x < grid.Width; x++)
        {
            int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
            for (int z = 0; z < depth; z += TerrainColumnBits.Width)
                if (ReadWord(horizontal, z, depth) != before.Solid[offset++]) throw Changed();
        }
        if (offset != before.Solid.Count) throw Changed();
    }

    public void RequireUnchanged(TimberbornInitialEnvironmentCapture captured)
    {
        if (!_reads.TryGetValue(captured, out var before))
        {
            if (!captured.SameReadings(Capture(captured.Grid))) throw Changed();
            return;
        }
        // A missing notification must never publish stale geometry. Always audit every
        // voxel after planning, and force a full read next time if validation fails.
        _terrainVerified = false;
        int solid = 0, soil = 0, water = 0;
        var domain = ReadSettledDomain(captured.Grid);
        // Stage the raw image before comparing all packed words. No image
        // can authorize reuse until soil and water have also been checked.
        if (_voxels is not null)
            _verifiedVoxels?.MatchesOrStage(_voxels, before.Solid, _indices.Stride, _indices.VerticalStride);
        Read(captured.Grid, domain, before.Solid,
            word => { if (solid >= before.Solid.Count || before.Solid[solid++] != word) throw Changed(); },
            sample => { if (soil >= before.Soil.Count || before.Soil[soil++] != sample) throw Changed(); },
            column => { if (water >= before.Water.Count || before.Water[water++] != column) throw Changed(); });
        if (domain != before.Domain || solid != before.Solid.Count || soil != before.Soil.Count || water != before.Water.Count)
            throw Changed();
        _terrainVerified = _lastTerrain is { } latest && ReferenceEquals(latest.Capture, captured);
        if (_terrainVerified) _verifiedVoxels?.Confirm(before.Solid);
    }

    private static InvalidOperationException Changed() =>
        new("Native environment changed during initial world capture; no projection was published.");

    private sealed record NativeRead(TimberbornWorldDomain? Domain, List<uint> Solid,
        IReadOnlyList<TimberbornSurfaceSoilSample> Soil, IReadOnlyList<TimberbornWaterColumnSample> Water);

    // Only release after the projection's final raw-order reread. The normalized
    // capture owns separate, immutable copies and may live for many more steps.
    internal void ReleaseRead(TimberbornInitialEnvironmentCapture capture)
    {
        if (!_reads.TryGetValue(capture, out var read) || !_reads.Remove(capture)) return;
        if (read.Soil is List<TimberbornSurfaceSoilSample> soil && read.Water is List<TimberbornWaterColumnSample> water)
        {
            soil.Clear();
            water.Clear();
            _availableSoil = soil;
            _availableWater = water;
        }
    }

    private TimberbornSurfaceSoilSample ReadSurface(int cell, int horizontal, Vector3Int surface)
    {
        if (!_columns.TryGetIndexAtCeiling(horizontal, surface.z, out int columnIndex))
            throw new InvalidOperationException("Native soil surface has no settled terrain-column index.");
        return new(cell, _moisture.SoilMoisture(columnIndex), _contamination.Contamination(columnIndex),
            _moisture.SoilIsMoist(surface), _contamination.SoilIsContaminated(surface));
    }

    // ReadOwnedSurfaces has already verified that this ceiling resolves to this
    // exact column. Both stock predicates resolve it again and compare against zero.
    private TimberbornSurfaceSoilSample ReadResolvedSurface(int cell, int index, Vector3Int surface)
    {
        if (_indexedSoil) return ReadIndexedSurface(cell, index);
        return new(cell, _moisture.SoilMoisture(index), _contamination.Contamination(index),
            _moisture.SoilIsMoist(surface), _contamination.SoilIsContaminated(surface));
    }

    private TimberbornSurfaceSoilSample ReadIndexedSurface(int cell, int index)
    {
        float moisture = _moisture.SoilMoisture(index);
        float contamination = _contamination.Contamination(index);
        return new(cell, moisture, contamination, moisture > 0, contamination > 0);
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
