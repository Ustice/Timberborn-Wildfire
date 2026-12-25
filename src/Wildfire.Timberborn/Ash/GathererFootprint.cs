using Timberborn.BlockSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Ash;

internal static class GathererFootprint
{
    internal static Vector3Int? Center(BlockObject block) =>
        block && block.Positioned && block.PositionedBlocks is { } blocks
            ? MiddleTile(blocks.GetOccupiedCoordinates()) : null;

    // A modded flag can span multiple tiles. Pick an occupied tile even for irregular shapes.
    internal static Vector3Int? MiddleTile(IEnumerable<Vector3Int> occupied)
    {
        using var tiles = occupied.GetEnumerator();
        if (!tiles.MoveNext()) return null;
        var first = tiles.Current;
        if (!tiles.MoveNext()) return first;

        var footprint = new List<Vector3Int> { first, tiles.Current };
        while (tiles.MoveNext()) footprint.Add(tiles.Current);
        footprint.Sort(static (a, b) => (a.x, a.y, a.z).CompareTo((b.x, b.y, b.z)));
        return footprint[footprint.Count / 2];
    }
}
