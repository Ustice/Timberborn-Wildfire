using Timberborn.TerrainSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireSafety;

// A packed terrain flag is also present on buildings and vegetation. Only
// native terrain voxels count as underground. The field has an extra air layer.
internal static class HeatTerrain
{
    public static bool Buried(this ITerrainService terrain, int x, int y, int z) =>
        z < terrain.Size.z && terrain.Underground(new Vector3Int(x, y, z));
}
