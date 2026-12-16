namespace Wildfire.Core;

/// <summary>Occupied cells whose fuel still belongs to this object, including spent cells.</summary>
public readonly record struct IgnitionFootprint(Guid Owner, int BaseLevel, IReadOnlyList<int> Cells)
{
    // Both accidental and planned sparks start on the actual base floor.
    // Check moisture after selection so water can't redirect a spark.
    public int? FirstFueledBase(FireGrid grid, IReadOnlyList<ushort> field) =>
        FirstFueledBase(grid, new BurnCells(field));

    internal int? FirstFueledBase(FireGrid grid, BurnCells field)
    {
        int layer = grid.Width * grid.Height;
        int first = grid.CellCount;
        foreach (int index in Cells)
            if (index < first && index / layer == BaseLevel && HasFuel(field[index]))
                first = index;
        return first < grid.CellCount ? first : null;
    }

    internal static bool HasFuel(ushort cell) => PackedCell.Terrain(cell) == 1 && PackedCell.Fuel(cell) > 0;
}
