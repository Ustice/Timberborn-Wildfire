using Timberborn.BlockSystem;
using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

// The bucket goes over the edge, then down the target column. The target
// itself can contain the burning object or the brigade's own water intake.
internal readonly record struct VerticalAccess(ITerrainService Terrain, IBlockService Blocks)
{
    internal bool Open(Vector3Int cell) =>
        !(Terrain.Contains(cell) && Terrain.Underground(cell)) && !Blocks.AnyObjectAt(cell);

    internal bool Clear(Vector3Int target, int deck)
    {
        for (int z = target.z + 1; z <= deck; z++)
            if (!Open(new(target.x, target.y, z))) return false;
        return true;
    }
}
