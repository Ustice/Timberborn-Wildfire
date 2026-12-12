using System;
using System.Collections.Generic;

namespace Wildfire.Core;

// A bounded set of possible bends for a return walk. Only the host can
// decide whether either leg is walkable. Visit nearby tiles first for ties.
public static class GroveDetour
{
    public static IEnumerable<int> Candidates(GroveExtent patch, int obstruction)
    {
        if ((uint)obstruction >= (uint)patch.Count)
            throw new ArgumentOutOfRangeException(nameof(obstruction));

        int x = obstruction % patch.Columns, y = obstruction / patch.Columns;
        for (int radius = 1; radius <= 2; radius++)
        {
            for (int row = Math.Max(0, y - radius); row <= Math.Min(y + radius, patch.Rows - 1); row++)
            for (int col = Math.Max(0, x - radius); col <= Math.Min(x + radius, patch.Columns - 1); col++)
            {
                if (Math.Max(Math.Abs(row - y), Math.Abs(col - x)) == radius)
                    yield return row * patch.Columns + col;
            }
        }
    }
}
