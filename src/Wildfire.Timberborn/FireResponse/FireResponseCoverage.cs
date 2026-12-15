using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.FireResponse;

/// <summary>Native surface coverage only; response admission still checks resources and safe routes.</summary>
public sealed class FireResponseCoverage : IUnloadableSingleton
{
    internal HashSet<FireBellStation> Bells { get; } = new();
    internal HashSet<WardenStation> Wardens { get; } = new();

    public void Unload()
    {
        Bells.Clear();
        Wardens.Clear();
    }

    // Only the review and confirmation dialogs need this. Read each live entrance
    // once, excluding any station the player plans to set alight.
    internal int CountOutside(FireGrid grid, BurnSite[] sites)
    {
        if (sites.Length == 0 || Bells.Count + Wardens.Count == 0) return sites.Length;
        var targets = sites.Select(site => site.Owner).ToHashSet();
        var ranges = new List<(Vector3 Access, int Radius)>();
        foreach (var bell in Bells)
            if (bell && bell.Operational && bell.Access.Accesses.Count > 0 &&
                !targets.Contains(bell.GetComponent<EntityComponent>().EntityId))
                ranges.Add((bell.Access.Accesses[0], FireBellStation.ResponseRange));
        foreach (var station in Wardens)
            if (station && station.Operational && station.Access.Accesses.Count > 0 &&
                !targets.Contains(station.GetComponent<EntityComponent>().EntityId))
                ranges.Add((station.Access.Accesses[0], WardenTargetSelector.ResponseRange));

        if (ranges.Count == 0) return sites.Length;
        int outside = 0;
        foreach (var site in sites)
        {
            var (x, y, z) = grid.FromIndex(site.Cell);
            if (!Covered(new(x, y, z))) outside++;
        }
        return outside;

        bool Covered(Vector3Int cell)
        {
            foreach (var range in ranges)
                if (Contains(range.Access, cell, range.Radius)) return true;
            return false;
        }
    }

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
