using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public readonly record struct TimberbornSurfaceSoilSample(int CellIndex, float Moisture, float Contamination,
    bool IsMoist, bool IsContaminated);
public readonly record struct TimberbornWaterColumnSample(int X, int Y, int Floor, int Ceiling,
    float Depth, float Contamination, float Overflow);

/// <summary>Copied native facts only. Solid voxels are NOT the simulator's packed Terrain domain.</summary>
public sealed partial class TimberbornInitialEnvironmentCapture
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
        : this(new IndexedTerrain(grid, ownedDomain, solidVoxelIndices), soilSurfaces, waterColumns) { }

    private readonly CapturedTerrain _terrain;
    private readonly SoilField _soil;
    private readonly WaterField _water;
    // Tokens identify exactly one pair of immutable captures. Keeping the
    // preceding capture itself would chain every water and soil image.
    private readonly object _sample = new();
    private readonly object? _matchedSample;

    // The provider checks terrain separately. Each field must also match its own
    // complete set of sites before it can reuse a previous coordinate array.
    internal TimberbornInitialEnvironmentCapture RefreshFields(
        IEnumerable<TimberbornSurfaceSoilSample> soil, IEnumerable<TimberbornWaterColumnSample> water) =>
        new(this, new SoilField(_terrain, soil, _soil), new WaterField(Grid, water, _water));

    private TimberbornInitialEnvironmentCapture(CapturedTerrain terrain,
        IEnumerable<TimberbornSurfaceSoilSample> soilSurfaces, IEnumerable<TimberbornWaterColumnSample> waterColumns)
    {
        _terrain = terrain;
        _soil = new(terrain, soilSurfaces, null);
        _water = new(terrain.Grid, waterColumns, null);
    }

    private TimberbornInitialEnvironmentCapture(TimberbornInitialEnvironmentCapture previous, SoilField soil, WaterField water)
    {
        _terrain = previous._terrain;
        _soil = soil;
        _water = water;
        // Terrain is inherited. With the same soil and water sites, compare
        // wet slots directly before rebuilding spans in grid coordinates.
        if ((_soil.SharesGeometry(previous._soil) && _water.SameLiquidLayers(previous._water)) ||
            previous.CompareMaterialBaseline(this))
            _matchedSample = previous._sample;
    }

    internal bool SharesSoilGeometry(TimberbornInitialEnvironmentCapture other) => _soil.SharesGeometry(other._soil);
    internal bool SharesWaterGeometry(TimberbornInitialEnvironmentCapture other) => _water.SharesGeometry(other._water);

    internal static TimberbornInitialEnvironmentCapture FromColumns(TimberbornWorldDomain domain,
        List<uint> words, List<TimberbornSurfaceSoilSample> soil, List<TimberbornWaterColumnSample> water) =>
        new(new ColumnTerrain(domain, words), soil, water);

    internal void WriteSolids(Span<byte> destination, byte code) => _terrain.WriteSolids(destination, code);

    public TimberbornWorldDomain? OwnedDomain => _terrain.OwnedDomain;
    public FireGrid Grid => _terrain.Grid;
    public IReadOnlyList<int> SolidVoxelIndices => _terrain.Indices;
    public IReadOnlyList<TimberbornSurfaceSoilSample> SoilSurfaces => _soil;
    public IReadOnlyList<TimberbornWaterColumnSample> WaterColumns => _water;
    private bool SameTerrain(TimberbornInitialEnvironmentCapture other) =>
        ReferenceEquals(_terrain, other._terrain) || _terrain.SameSolids(other._terrain);

    internal bool SameReadings(TimberbornInitialEnvironmentCapture other) => Grid == other.Grid && OwnedDomain == other.OwnedDomain &&
        SameTerrain(other) && SoilSurfaces.SequenceEqual(other.SoilSurfaces) && WaterColumns.SequenceEqual(other.WaterColumns);

    internal IEnumerable<TimberbornInitialLiquidContact> ReadContacts(uint[]? targetIds = null)
    {
        var grid = Grid;
        int layerSize = grid.Width * grid.Height;
        int i = 0;
        while (_water.TryReadWet(ref i, out var column))
        {
            int end = Math.Min(column.Ceiling, grid.Depth);
            if (column.Floor >= end) continue;
            int cell = grid.ToIndex(column.X, column.Y, column.Floor);
            // Relative heights preserve even shallow films on elevated channels.
            for (int z = column.Floor; z < end; z++, cell += layerSize)
            {
                double depth = (double)column.Depth - (z - column.Floor);
                if (depth <= 0) break;
                if (targetIds is not null && targetIds[cell] == 0) continue;
                yield return new(cell, column.Floor, column.Ceiling, Math.Min(1d, depth), column.Contamination);
            }
        }
    }

    // Reconciliation owns static material only. Fractional liquid movement within the same
    // occupied voxels and ambient soil fields do not change that material baseline.
    internal bool SameMaterialBaseline(TimberbornInitialEnvironmentCapture other)
    {
        if (!ReferenceEquals(_matchedSample, other._sample) && !ReferenceEquals(other._matchedSample, _sample))
            return CompareMaterialBaseline(other);
#if WILDFIRE_VERIFY_PROJECTION
        if (!CompareMaterialBaseline(other))
            throw new InvalidOperationException("Paired field comparison differs from the live baseline.");
#endif
        return true;
    }

    private bool CompareMaterialBaseline(TimberbornInitialEnvironmentCapture other)
    {
        if (Grid != other.Grid || OwnedDomain != other.OwnedDomain || !SameTerrain(other) ||
            !_soil.SameCells(other._soil)) return false;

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
        while (_water.TryReadWet(ref index, out var column))
        {
            double depth = Math.Min((double)column.Depth, Math.Min(column.Ceiling, Grid.Depth) - column.Floor);
            if (depth > 0) return (Grid.ToIndex(column.X, column.Y, column.Floor), (int)Math.Ceiling(depth), column.Contamination > 0);
        }
        return default;
    }

    // Open soil takes precedence over liquid in TimberbornMaterialBaseline.
    // It still receives flood contact and contamination through the field updates.
    private bool IsSoil(int cell) => _soil.Contains(cell);

    private static bool NonnegativeFinite(float value) => value >= 0 && value <= float.MaxValue;
}
