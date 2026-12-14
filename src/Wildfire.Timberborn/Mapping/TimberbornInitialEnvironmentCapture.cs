using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public readonly record struct TimberbornSurfaceSoilSample(int CellIndex, float Moisture, float Contamination,
    bool IsMoist, bool IsContaminated);
public readonly record struct TimberbornWaterColumnSample(int X, int Y, int Floor, int Ceiling,
    float Depth, float Contamination, float Overflow);

/// <summary>Copied native facts only. Solid voxels are NOT the simulator's packed Terrain domain.</summary>
public sealed class TimberbornInitialEnvironmentCapture
{
    public TimberbornInitialEnvironmentCapture(FireGrid grid, IEnumerable<int> solidVoxelIndices,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns)
        : this(grid, solidVoxelIndices, soilSurfaces, waterColumns, null) { }

    public static TimberbornInitialEnvironmentCapture ForOwnedDomain(TimberbornWorldDomain ownedDomain, IEnumerable<int> solidVoxelIndices,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns) =>
        new((ownedDomain ?? throw new ArgumentNullException(nameof(ownedDomain))).WorldGrid,
            solidVoxelIndices, soilSurfaces, waterColumns, ownedDomain);

    private TimberbornInitialEnvironmentCapture(FireGrid grid, IEnumerable<int> solidVoxelIndices,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns,
        TimberbornWorldDomain? ownedDomain)
        : this(new CapturedTerrain(grid, ownedDomain, solidVoxelIndices), soilSurfaces, waterColumns, null) { }

    private readonly CapturedTerrain _terrain;
    private readonly TimberbornSurfaceSoilSample[] _soil;
    private readonly TimberbornWaterColumnSample[] _water;

    // Each capture has its own lifetime for verification. Only an identical
    // current field on the same immutable terrain may share the validated rows.
    internal TimberbornInitialEnvironmentCapture RefreshFields(
        IEnumerable<TimberbornSurfaceSoilSample> soil, IEnumerable<TimberbornWaterColumnSample> water) =>
        new(_terrain, soil, water, this);

    private TimberbornInitialEnvironmentCapture(CapturedTerrain terrain,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns,
        TimberbornInitialEnvironmentCapture? previous)
    {
        _terrain = terrain;
        _soil = NativeFieldOrder.Soil(terrain.Grid, soilSurfaces, previous?._soil);
        _water = NativeFieldOrder.Water(waterColumns, previous?._water);
        if (previous is not null && ReferenceEquals(_soil, previous._soil)) SoilSurfaces = previous.SoilSurfaces;
        else
        {
            ValidateSoil(terrain, _soil);
            SoilSurfaces = Array.AsReadOnly(_soil);
        }
        if (previous is not null && ReferenceEquals(_water, previous._water)) WaterColumns = previous.WaterColumns;
        else
        {
            ValidateWater(terrain.Grid, _water);
            WaterColumns = Array.AsReadOnly(_water);
        }
    }

    private static void ValidateSoil(CapturedTerrain terrain, TimberbornSurfaceSoilSample[] soil)
    {
        var grid = terrain.Grid;
        int stride = grid.Width * grid.Height;
        for (int index = 0; index < soil.Length; index++)
        {
            var sample = soil[index];
            grid.FromIndex(sample.CellIndex);
            if (index > 0 && sample.CellIndex == soil[index - 1].CellIndex)
                throw new ArgumentException("Duplicate native surface identity.");
            if (terrain.OwnedDomain is { } domain && sample.CellIndex / stride > domain.TerrainGrid.Depth)
                throw new ArgumentException("Native surface geometry exceeds its captured terrain domain.");
            if (terrain.Contains(sample.CellIndex) || sample.CellIndex < stride ||
                !terrain.Contains(sample.CellIndex - stride) || !NonnegativeFinite(sample.Moisture) ||
                !NonnegativeFinite(sample.Contamination) || sample.IsMoist != (sample.Moisture > 0) ||
                sample.IsContaminated != (sample.Contamination > 0))
                throw new ArgumentException($"Invalid surface at {grid.FromIndex(sample.CellIndex)} " +
                    $"solid={terrain.Contains(sample.CellIndex)} supported={sample.CellIndex >= stride && terrain.Contains(sample.CellIndex - stride)} " +
                    $"moisture={sample.Moisture:R}/{sample.IsMoist} contamination={sample.Contamination:R}/{sample.IsContaminated}.");
        }
    }

    private static void ValidateWater(FireGrid grid, TimberbornWaterColumnSample[] water)
    {
        int previousX = -1, previousY = -1, previousCeiling = -1;
        foreach (var column in water)
        {
            if (column.X != previousX || column.Y != previousY) previousCeiling = -1;
            if (column.X < 0 || column.X >= grid.Width || column.Y < 0 || column.Y >= grid.Height ||
                column.Floor < 0 || column.Ceiling <= column.Floor || column.Ceiling > byte.MaxValue || column.Floor < previousCeiling ||
                !NonnegativeFinite(column.Depth) || !NonnegativeFinite(column.Contamination) || !NonnegativeFinite(column.Overflow))
                throw new ArgumentException($"Malformed native water column {column} previous ceiling={previousCeiling}.");
            previousX = column.X; previousY = column.Y; previousCeiling = column.Ceiling;
        }
    }

    private sealed class CapturedTerrain
    {
        private readonly int[] _solid;
        private readonly System.Collections.BitArray? _occupied;

        internal CapturedTerrain(FireGrid grid, TimberbornWorldDomain? ownedDomain, IEnumerable<int> indices)
        {
            if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0) throw new ArgumentOutOfRangeException(nameof(grid));
            _ = checked(grid.Width * grid.Height * grid.Depth);
            // The column reader already emits increasing indices. Keep the private
            // copy and canonical ordering for independent, unordered captures too.
            var solid = indices.ToArray();
            for (int i = 1; i < solid.Length; i++)
                if (solid[i] < solid[i - 1])
                {
                    Array.Sort(solid);
                    break;
                }
            // Bound the support index by the size of the solid list. Very sparse
            // grids can search that sorted list directly without a grid allocation.
            if ((grid.CellCount - 1) / 32 < solid.Length)
                _occupied = new(grid.CellCount);
            for (int index = 0; index < solid.Length; index++)
            {
                int cell = solid[index];
                grid.FromIndex(cell);
                if (index > 0 && cell == solid[index - 1]) throw new ArgumentException("Duplicate native geometry.");
                if (ownedDomain is not null && cell / (grid.Width * grid.Height) >= ownedDomain.TerrainGrid.Depth)
                    throw new ArgumentException("Native solid geometry exceeds its captured terrain domain.");
                _occupied?.Set(cell, true);
            }
            Grid = grid; OwnedDomain = ownedDomain; Indices = Array.AsReadOnly(solid);
            _solid = solid;
        }
        internal FireGrid Grid { get; }
        internal TimberbornWorldDomain? OwnedDomain { get; }
        internal IReadOnlyList<int> Indices { get; }
        internal bool Contains(int cell) => _occupied?[cell] ?? Array.BinarySearch(_solid, cell) >= 0;
    }

    public TimberbornWorldDomain? OwnedDomain => _terrain.OwnedDomain;
    public FireGrid Grid => _terrain.Grid;
    public IReadOnlyList<int> SolidVoxelIndices => _terrain.Indices;
    public IReadOnlyList<TimberbornSurfaceSoilSample> SoilSurfaces { get; }
    public IReadOnlyList<TimberbornWaterColumnSample> WaterColumns { get; }
    private bool SameTerrain(TimberbornInitialEnvironmentCapture other) =>
        ReferenceEquals(_terrain, other._terrain) || SolidVoxelIndices.SequenceEqual(other.SolidVoxelIndices);

    internal bool SameReadings(TimberbornInitialEnvironmentCapture other) => Grid == other.Grid && OwnedDomain == other.OwnedDomain &&
        SameTerrain(other) && SoilSurfaces.SequenceEqual(other.SoilSurfaces) && WaterColumns.SequenceEqual(other.WaterColumns);

    internal IEnumerable<TimberbornInitialLiquidContact> ReadContacts()
    {
        foreach (var column in WaterColumns)
        {
            int end = Math.Min(column.Ceiling, Grid.Depth);
            // Relative heights preserve even shallow films on elevated channels.
            for (int z = column.Floor; z < end; z++)
            {
                double overlap = Math.Min(1d, (double)column.Depth - (z - column.Floor));
                if (overlap <= 0) break;
                yield return new(Grid.ToIndex(column.X, column.Y, z), column.Floor, column.Ceiling,
                    overlap, column.Contamination);
            }
        }
    }

    // Reconciliation owns static material only. Fractional liquid movement within the same
    // occupied voxels and ambient soil fields do not change that material baseline.
    internal bool SameMaterialBaseline(TimberbornInitialEnvironmentCapture other)
    {
        if (Grid != other.Grid || OwnedDomain != other.OwnedDomain || !SameTerrain(other) ||
            _soil.Length != other._soil.Length) return false;
        for (int i = 0; i < _soil.Length; i++)
            if (_soil[i].CellIndex != other._soil[i].CellIndex) return false;

        if (ReferenceEquals(_water, other._water)) return true;
        // Water columns have canonical tile/floor order. Skip matching spans
        // directly. Only look up soil when an occupied span actually differs.
        int left = 0, right = 0;
        var a = NextLiquid(ref left);
        var b = other.NextLiquid(ref right);
        while (a.Cells != 0 || b.Cells != 0)
        {
            if (a == b)
            {
                a = NextLiquid(ref left);
                b = other.NextLiquid(ref right);
            }
            else if (a.Cells == 1 && IsSoil(a.Start)) a = NextLiquid(ref left);
            else if (b.Cells == 1 && IsSoil(b.Start)) b = other.NextLiquid(ref right);
            else return false;
        }
        return true;
    }

    private (int Start, int Cells, bool Badwater) NextLiquid(ref int index)
    {
        while (index < _water.Length)
        {
            ref readonly var column = ref _water[index++];
            double depth = Math.Min((double)column.Depth, Math.Min(column.Ceiling, Grid.Depth) - column.Floor);
            if (depth > 0) return (Grid.ToIndex(column.X, column.Y, column.Floor), (int)Math.Ceiling(depth), column.Contamination > 0);
        }
        return default;
    }

    // Open soil takes precedence over liquid in TimberbornMaterialBaseline.
    // It still receives flood contact and contamination through the field updates.
    private bool IsSoil(int cell)
    {
        int low = 0, high = _soil.Length - 1;
        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            int candidate = _soil[mid].CellIndex;
            if (candidate == cell) return true;
            if (candidate < cell) low = mid + 1;
            else high = mid - 1;
        }
        return false;
    }

    private static bool NonnegativeFinite(float value) => value >= 0 && !float.IsInfinity(value) && !float.IsNaN(value);
}
