using Timberborn.BlockSystem;
using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

// The bucket goes over the edge, then down the target column.
internal readonly record struct VerticalAccess(ITerrainService Terrain, IBlockService Blocks)
{
    private bool SolidGround(Vector3Int cell) => Terrain.Contains(cell) && Terrain.Underground(cell);

    internal bool ClearIntake(Vector3Int input, int deck)
    {
        // Only the intake itself may occupy the bottom of the water column.
        for (int z = input.z + 1; z <= deck; z++)
        {
            var cell = new Vector3Int(input.x, input.y, z);
            if (SolidGround(cell) || Blocks.AnyObjectAt(cell)) return false;
        }
        return true;
    }

    internal bool OpenAboveFire(Vector3Int fire, int level)
    {
        var cell = new Vector3Int(fire.x, fire.y, level);
        if (SolidGround(cell)) return false;
        if (!Blocks.AnyObjectAt(cell)) return true;

        // A pine's crown occupies two more blocks above its burning trunk.
        // Allow the target itself, but never another roof or a shared floor.
        if (!Blocks.AnyObjectAt(fire)) return false;
        var target = Blocks.GetObjectsAt(fire);
        var overhead = Blocks.GetObjectsAt(cell);
        return target.Count == 1 && overhead.Count == 1 && ReferenceEquals(target[0], overhead[0]);
    }
}
