namespace Wildfire.Timberborn.Runtime;

public static class TimberbornAutoDispatchPolicy
{
    // Official Lakes includes all 33 vertical layers. Keep the dense GPU buffers bounded.
    public const int CellLimit = 256 * 256 * 33;

    public static bool IsAllowedCellCount(int cellCount)
    {
        if (cellCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cellCount), cellCount, "Cell count cannot be negative.");
        }

        return cellCount <= CellLimit;
    }
}
