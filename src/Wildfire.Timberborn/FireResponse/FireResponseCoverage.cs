using Timberborn.BlockSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireResponse;

/// <summary>Native surface coverage only; response admission still checks resources and safe routes.</summary>
internal static class FireResponseCoverage
{
    internal static IEnumerable<Vector3Int> Surfaces(StackableBlockService surfaces, Vector3Int size,
        Vector3 access, int radius)
    {
        foreach (var surface in surfaces.GetGroundOrStackableBlocks(Columns(access, size, radius), true))
            if (Contains(access, surface, radius)) yield return surface;
    }

    internal static bool Contains(Vector3 access, Vector3Int surface, int radius) =>
        (new Vector3(surface.x + .5f, surface.z, surface.y + .5f) - access).sqrMagnitude <= radius * radius;

    internal static IEnumerable<Vector2Int> Columns(Vector3 access, Vector3Int size, int radius)
    {
        int minX = Math.Max(0, (int)Math.Floor(access.x - radius));
        int maxX = Math.Min(size.x - 1, (int)Math.Floor(access.x + radius));
        int minY = Math.Max(0, (int)Math.Floor(access.z - radius));
        int maxY = Math.Min(size.y - 1, (int)Math.Floor(access.z + radius));
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
            yield return new(x, y);
    }
}
