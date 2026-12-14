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
        : this(new CapturedTerrain(grid, ownedDomain, solidVoxelIndices), soilSurfaces, waterColumns) { }

    private readonly CapturedTerrain _terrain;

    // The provider may share this immutable geometry only after rereading every native
    // solid voxel. Soil and water are newly copied and validated for every capture.
    internal TimberbornInitialEnvironmentCapture RefreshFields(
        IEnumerable<TimberbornSurfaceSoilSample> soil, IEnumerable<TimberbornWaterColumnSample> water) =>
        new(_terrain, soil, water);

    private TimberbornInitialEnvironmentCapture(CapturedTerrain terrain,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns)
    {
        _terrain = terrain;
        var grid = terrain.Grid;
        var soil = NativeFieldOrder.Soil(grid, soilSurfaces);
        var water = NativeFieldOrder.Water(waterColumns);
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
        SoilSurfaces = Array.AsReadOnly(soil); WaterColumns = Array.AsReadOnly(water);
    }

    private sealed class CapturedTerrain
    {
        private readonly HashSet<int> _solid;
        internal CapturedTerrain(FireGrid grid, TimberbornWorldDomain? ownedDomain, IEnumerable<int> indices)
        {
            if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0) throw new ArgumentOutOfRangeException(nameof(grid));
            _ = checked(grid.Width * grid.Height * grid.Depth);
            var solid = indices.OrderBy(cell => cell).ToArray();
            for (int index = 0; index < solid.Length; index++)
            {
                int cell = solid[index];
                grid.FromIndex(cell);
                if (index > 0 && cell == solid[index - 1]) throw new ArgumentException("Duplicate native geometry.");
                if (ownedDomain is not null && cell / (grid.Width * grid.Height) >= ownedDomain.TerrainGrid.Depth)
                    throw new ArgumentException("Native solid geometry exceeds its captured terrain domain.");
            }
            Grid = grid; OwnedDomain = ownedDomain; Indices = Array.AsReadOnly(solid);
            _solid = solid.ToHashSet();
        }
        internal FireGrid Grid { get; }
        internal TimberbornWorldDomain? OwnedDomain { get; }
        internal IReadOnlyList<int> Indices { get; }
        internal bool Contains(int cell) => _solid.Contains(cell);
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
    internal bool SameMaterialBaseline(TimberbornInitialEnvironmentCapture other) => Grid == other.Grid && OwnedDomain == other.OwnedDomain &&
        SameTerrain(other) &&
        SoilSurfaces.Select(sample => sample.CellIndex).SequenceEqual(other.SoilSurfaces.Select(sample => sample.CellIndex)) &&
        LiquidMaterialColumns().SequenceEqual(other.LiquidMaterialColumns());

    private IEnumerable<(int X, int Y, int Floor, int Cells, bool Badwater)> LiquidMaterialColumns()
    {
        foreach (var column in WaterColumns)
        {
            double depth = Math.Min((double)column.Depth, Math.Min(column.Ceiling, Grid.Depth) - column.Floor);
            if (depth > 0) yield return (column.X, column.Y, column.Floor, (int)Math.Ceiling(depth), column.Contamination > 0);
        }
    }
    private static bool NonnegativeFinite(float value) => value >= 0 && !float.IsInfinity(value) && !float.IsNaN(value);
}
