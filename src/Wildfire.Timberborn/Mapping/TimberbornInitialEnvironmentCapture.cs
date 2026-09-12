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
    {
        if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0) throw new ArgumentOutOfRangeException(nameof(grid));
        _ = checked(grid.Width * grid.Height * grid.Depth);
        var solid = solidVoxelIndices.OrderBy(cell => cell).ToArray();
        var soil = soilSurfaces.OrderBy(sample => sample.CellIndex).ToArray();
        var water = waterColumns.OrderBy(column => column.Y).ThenBy(column => column.X).ThenBy(column => column.Floor).ToArray();
        if (solid.Where((cell, index) => index > 0 && cell == solid[index - 1]).Any() ||
            soil.Where((sample, index) => index > 0 && sample.CellIndex == soil[index - 1].CellIndex).Any())
            throw new ArgumentException("Duplicate native geometry or surface identity.");
        foreach (int cell in solid.Concat(soil.Select(sample => sample.CellIndex))) grid.FromIndex(cell);
        if (ownedDomain is not null && (solid.Any(cell => cell / (grid.Width * grid.Height) >= ownedDomain.TerrainGrid.Depth) ||
            soil.Any(sample => sample.CellIndex / (grid.Width * grid.Height) > ownedDomain.TerrainGrid.Depth)))
            throw new ArgumentException("Native solid/surface geometry exceeds its captured terrain domain.");
        var solidSet = solid.ToHashSet();
        if (soil.Any(sample => solidSet.Contains(sample.CellIndex) || sample.CellIndex < grid.Width * grid.Height ||
                !solidSet.Contains(sample.CellIndex - grid.Width * grid.Height) || !NonnegativeFinite(sample.Moisture) ||
                !NonnegativeFinite(sample.Contamination) || sample.IsMoist != (sample.Moisture > 0) ||
                sample.IsContaminated != (sample.Contamination > 0)))
            throw new ArgumentException("Surface soil must be finite and located above solid native terrain, not in it.");
        int previousX = -1, previousY = -1, previousCeiling = -1;
        foreach (var column in water)
        {
            if (column.X != previousX || column.Y != previousY) previousCeiling = -1;
            if (column.X < 0 || column.X >= grid.Width || column.Y < 0 || column.Y >= grid.Height ||
                column.Floor < 0 || column.Ceiling <= column.Floor || column.Ceiling > byte.MaxValue || column.Floor < previousCeiling ||
                !NonnegativeFinite(column.Depth) || !NonnegativeFinite(column.Contamination) || !NonnegativeFinite(column.Overflow))
                throw new ArgumentException("Malformed native water column.");
            previousX = column.X; previousY = column.Y; previousCeiling = column.Ceiling;
        }
        OwnedDomain = ownedDomain;
        Grid = grid; SolidVoxelIndices = Array.AsReadOnly(solid); SoilSurfaces = Array.AsReadOnly(soil); WaterColumns = Array.AsReadOnly(water);
    }

    public TimberbornWorldDomain? OwnedDomain { get; }
    public FireGrid Grid { get; }
    public IReadOnlyList<int> SolidVoxelIndices { get; }
    public IReadOnlyList<TimberbornSurfaceSoilSample> SoilSurfaces { get; }
    public IReadOnlyList<TimberbornWaterColumnSample> WaterColumns { get; }
    internal bool SameReadings(TimberbornInitialEnvironmentCapture other) => Grid == other.Grid && OwnedDomain == other.OwnedDomain &&
        SolidVoxelIndices.SequenceEqual(other.SolidVoxelIndices) && SoilSurfaces.SequenceEqual(other.SoilSurfaces) && WaterColumns.SequenceEqual(other.WaterColumns);

    // Reconciliation owns static material only. Fractional liquid movement within the same
    // occupied voxels and ambient soil fields do not change that material baseline.
    internal bool SameMaterialBaseline(TimberbornInitialEnvironmentCapture other) => Grid == other.Grid && OwnedDomain == other.OwnedDomain &&
        SolidVoxelIndices.SequenceEqual(other.SolidVoxelIndices) &&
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
