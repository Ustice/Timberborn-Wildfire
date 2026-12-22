using Timberborn.BlockSystem;
using Timberborn.Buildings;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

// A test needs an unpaused building. A real fire can affect a paused one too.
internal sealed class TimberbornQaBuildingBurnoutStimulusTargets : ITimberbornQaBuildingBurnoutStimulusTargetProvider
{
    private readonly IBlockService _blocks;

    public TimberbornQaBuildingBurnoutStimulusTargets(IBlockService blocks) => _blocks = blocks;

    public TimberbornQaBuildingBurnoutStimulusTarget FindTarget(FireGrid grid) =>
        FindFirstUsableTarget(grid, cell => _blocks
            .GetObjectsWithComponentAt<PausableBuilding>(new Vector3Int(cell.X, cell.Y, cell.Z))
            .Any(static building => !building.Paused));

    internal static TimberbornQaBuildingBurnoutStimulusTarget FindFirstUsableTarget(
        FireGrid grid,
        Func<(int X, int Y, int Z), bool> isUsable)
    {
        for (int index = 0; index < grid.CellCount; index++)
        {
            var cell = grid.FromIndex(index);
            if (isUsable(cell))
                return new(index, cell.X, cell.Y, cell.Z, ScannedCellCount: index + 1);
        }

        throw new InvalidOperationException(
            "No unpaused pausable Timberborn building cell was found for QA burnout stimulus.");
    }
}
