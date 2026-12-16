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

    private readonly record struct Range(Vector3 Access, int Radius, Watch Duty);
    private enum Watch { Outside, Unstaffed, Keeper, Warden }

    // Read open entrances once per review or visible warning. A station in
    // the proposed ignition set cannot protect its own planned burn.
    private List<Range> OpenRanges(HashSet<Guid>? targets)
    {
        var ranges = new List<Range>(Bells.Count + Wardens.Count);
        foreach (var bell in Bells)
            if (bell && bell.Operational && bell.Access.Accesses.Count > 0 &&
                targets?.Contains(bell.GetComponent<EntityComponent>().EntityId) != true)
                ranges.Add(new(bell.Access.Accesses[0], FireBellStation.ResponseRange,
                    bell.HasKeeper ? Watch.Keeper : Watch.Unstaffed));
        foreach (var station in Wardens)
            if (station && station.Operational && station.Access.Accesses.Count > 0 &&
                targets?.Contains(station.GetComponent<EntityComponent>().EntityId) != true)
                ranges.Add(new(station.Access.Accesses[0], WardenTargetSelector.ResponseRange,
                    station.HasWardenOnShift ? Watch.Warden : Watch.Unstaffed));
        return ranges;
    }

    private static Watch WatchAt(FireGrid grid, int index, List<Range> ranges)
    {
        var (x, y, z) = grid.FromIndex(index);
        var cell = new Vector3Int(x, y, z);
        var watch = Watch.Outside;
        foreach (var range in ranges)
        {
            if (!Contains(range.Access, cell, range.Radius)) continue;
            if (range.Duty != Watch.Unstaffed) return range.Duty;
            watch = Watch.Unstaffed;
        }
        return watch;
    }

    internal string AlertKey(FireGrid grid, int cell) => WatchAt(grid, cell, OpenRanges(null)) switch
    {
        Watch.Keeper => "Wildfire.FireAlert.Keeper",
        Watch.Warden => "Wildfire.FireAlert.Warden",
        Watch.Unstaffed => "Wildfire.FireAlert.Unstaffed",
        _ => "Wildfire.FireAlert.Outside"
    };

    internal (int Outside, int Unstaffed) Review(FireGrid grid, BurnSite[] sites)
    {
        if (sites.Length == 0 || Bells.Count + Wardens.Count == 0) return (sites.Length, 0);
        var ranges = OpenRanges(sites.Select(site => site.Owner).ToHashSet());
        if (ranges.Count == 0) return (sites.Length, 0);
        int outside = 0, unstaffed = 0;
        foreach (var site in sites)
        {
            var watch = WatchAt(grid, site.Cell, ranges);
            if (watch == Watch.Outside) outside++;
            if (watch == Watch.Unstaffed) unstaffed++;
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
