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
    internal (int Outside, int Unstaffed) Review(FireGrid grid, BurnSite[] sites)
    {
        if (sites.Length == 0 || Bells.Count + Wardens.Count == 0) return (sites.Length, 0);
        var targets = sites.Select(site => site.Owner).ToHashSet();
        var ranges = new List<(Vector3 Access, int Radius, bool Staffed)>();
        foreach (var bell in Bells)
            if (bell && bell.Operational && bell.Access.Accesses.Count > 0 &&
                !targets.Contains(bell.GetComponent<EntityComponent>().EntityId))
                ranges.Add((bell.Access.Accesses[0], FireBellStation.ResponseRange, bell.HasKeeper));
        foreach (var station in Wardens)
            if (station && station.Operational && station.Access.Accesses.Count > 0 &&
                !targets.Contains(station.GetComponent<EntityComponent>().EntityId))
                ranges.Add((station.Access.Accesses[0], WardenTargetSelector.ResponseRange, station.HasWardenOnShift));

        if (ranges.Count == 0) return (sites.Length, 0);
        int outside = 0, unstaffed = 0;
        foreach (var site in sites)
        {
            var (x, y, z) = grid.FromIndex(site.Cell);
            var cell = new Vector3Int(x, y, z);
            bool covered = false, staffed = false;
            foreach (var range in ranges)
            {
                if (!Contains(range.Access, cell, range.Radius)) continue;
                covered = true;
                if (!range.Staffed) continue;
                staffed = true;
                break;
            }
            if (!covered) outside++;
            else if (!staffed) unstaffed++;
        }
        return (outside, unstaffed);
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
