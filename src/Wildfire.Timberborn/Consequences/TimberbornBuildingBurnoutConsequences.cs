using Timberborn.BlockSystem;
using Timberborn.Buildings;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed class TimberbornPausableBuildingBurnoutConsequenceApi :
    ITimberbornBuildingBurnoutConsequenceApi
{
    private readonly FireGrid _grid;
    private readonly IBlockService _blockService;

    public TimberbornPausableBuildingBurnoutConsequenceApi(FireGrid grid, IBlockService blockService)
    {
        _grid = grid;
        _blockService = blockService ?? throw new ArgumentNullException(nameof(blockService));
    }

    public TimberbornBuildingBurnoutConsequenceResult ApplyConsequence(
        TimberbornBuildingBurnoutConsequence consequence)
    {
        (int x, int y, int z) = _grid.FromIndex(consequence.CellIndex);
        Vector3Int coordinates = new(x, y, z);
        PausableBuilding[] pausableBuildings = _blockService
            .GetObjectsWithComponentAt<PausableBuilding>(coordinates)
            .ToArray();
        return new TimberbornBuildingBurnoutConsequenceResult(
            MatchedBuildingCell: pausableBuildings.Length > 0,
            AppliedConsequence: false);
    }
}
