using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Desired unowned material underneath native contributors. This contains no initial or current
/// wetness, heat, ash, stock or burn history. Environmental field updates have a separate boundary.
/// </summary>
public sealed class TimberbornMaterialBaseline
{
    private static readonly FireSimBaselineDefinition[] Definitions =
    {
        FireSimBaselineDefinition.Empty, FireSimBaselineDefinition.SolidTerrain, FireSimBaselineDefinition.OpenSoil,
        FireSimBaselineDefinition.Water, FireSimBaselineDefinition.Badwater
    };
    // Planning visits every grid cell. One byte per cell avoids hash lookups and
    // keeps even predominantly empty world domains smaller than dense definitions.
    private readonly byte[] _cells;

    public TimberbornMaterialBaseline(FireGrid grid, IEnumerable<KeyValuePair<int, FireSimBaselineDefinition>> cells)
    {
        if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0)
            throw new ArgumentOutOfRangeException(nameof(grid));
        _ = checked(grid.Width * grid.Height * grid.Depth);
        if (cells is null) throw new ArgumentNullException(nameof(cells));
        var copied = new byte[grid.CellCount];
        var seen = new HashSet<int>();
        foreach (var entry in cells)
        {
            grid.FromIndex(entry.Key);
            if (!seen.Add(entry.Key))
                throw new ArgumentException("Each baseline cell must have one definition.", nameof(cells));
            int definition = Array.IndexOf(Definitions, entry.Value);
            if (definition < 0) throw new ArgumentException("Baseline requires a canonical material definition.", nameof(cells));
            copied[entry.Key] = checked((byte)definition);
        }
        Grid = grid;
        _cells = copied;
    }

    public FireGrid Grid { get; }

    public FireSimBaselineDefinition GetCell(int cellIndex)
    {
        if ((uint)cellIndex >= (uint)_cells.Length)
            throw new ArgumentOutOfRangeException(nameof(cellIndex), "Index must be inside the fire grid.");
        return Definitions[_cells[cellIndex]];
    }
}
