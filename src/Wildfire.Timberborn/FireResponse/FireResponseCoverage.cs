using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;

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
    private enum Watch
    {
        Outside, BellClosed, BellDamaged, BellHot, StationClosed, StationDamaged, StationHot, Disconnected,
        NoWarden, NoKeeper, WardenOffDuty, KeeperOffDuty, AwaitingKeeper, NoBrigade, NoCrew, DistantCrew,
        NoBucketStorage, NoPickup, NoWater, WardenAway, Keeper, Warden
    }

    // Read entrances once per review or visible warning. A station in
    // the proposed ignition set cannot protect its own planned burn.
    private List<Range> ResponseRanges(HashSet<Guid>? targets, Func<FireBellStation, bool>? waterCheck = null)
    {
        var ranges = new List<Range>(Bells.Count + Wardens.Count);
        foreach (var bell in Bells)
            if (bell && bell.Finished && (targets is null || bell.Operational) && bell.Access.Accesses.Count > 0 &&
                targets?.Contains(bell.GetComponent<EntityComponent>().EntityId) != true)
            {
                var watch = BellWatch(bell, targets);
                if (watch == Watch.Keeper && waterCheck?.Invoke(bell) == false) watch = Watch.NoPickup;
                ranges.Add(new(bell.Access.Accesses[0], FireBellStation.ResponseRange, watch));
            }
        foreach (var station in Wardens)
        {
            if (!station || !station.Finished || station.Access.Accesses.Count == 0 ||
                targets?.Contains(station.GetComponent<EntityComponent>().EntityId) == true) continue;
            Watch duty;
            if (station.Operational) duty = WardenWatch(station, planningBurn: targets is not null);
            else
            {
                // A closed post explains a fire alert but offers no burn coverage.
                if (targets is not null) continue;
                var fire = station.GetComponent<OwnedStructureFireStatus>();
                if (fire is { Dangerous: true }) duty = Watch.StationHot;
                else if (fire is { Damaged: true }) duty = Watch.StationDamaged;
                else duty = Watch.StationClosed;
            }
            ranges.Add(new(station.Access.Accesses[0], WardenTargetSelector.ResponseRange, duty));
        }
        return ranges;
    }

    internal static bool OnWatch(FireBellStation bell) => BellWatch(bell, null) == Watch.Keeper;
    internal static bool OnWatch(WardenStation station) => station.Operational && WardenWatch(station, planningBurn: false) == Watch.Warden;

    private static Watch BellWatch(FireBellStation bell, HashSet<Guid>? targets)
    {
        // A closed bell can explain a warning but never covers a planned burn.
        if (!bell.Operational)
        {
            var status = bell.GetComponent<OwnedStructureFireStatus>();
            if (status is { Dangerous: true }) return Watch.BellHot;
            return status is { Damaged: true } ? Watch.BellDamaged : Watch.BellClosed;
        }
        if (!ResponseWorkplace.HasDistrict(bell.Workplace)) return Watch.Disconnected;
        if (bell.KeeperIssue is { } issue)
            return issue switch
            {
                BellStandby.OffDuty => Watch.KeeperOffDuty,
                BellStandby.AwaitingKeeper => Watch.AwaitingKeeper,
                _ => Watch.NoKeeper
            };
        var shortage = BrigadeStaffing.CoverageShortage(bell, targets);
        if (shortage == BellStandby.NoParticipation) return Watch.NoBrigade;
        if (shortage == BellStandby.NoCrew) return Watch.NoCrew;
        if (shortage == BellStandby.OutOfRange) return Watch.DistantCrew;
        // Tank settings can change while the game and the bell roster are paused.
        return BrigadeStorage.HasStorageForTrip(bell, targets) ? Watch.Keeper : Watch.NoBucketStorage;
    }

    private static Watch WardenWatch(WardenStation station, bool planningBurn)
    {
        if (!ResponseWorkplace.HasDistrict(station.Workplace)) return Watch.Disconnected;
        if (station.WardenOnShift is not { } worker)
            return station.Workplace.NumberOfAssignedWorkers == 0 ? Watch.NoWarden : Watch.WardenOffDuty;
        // A reserved unit can already belong to the outgoing Warden. Count
        // physical water here. Only the actual trip checks reservations.
        if (worker.GetComponent<WardenEquipment>()?.Loaded == true) return Watch.Warden;
        if (station.Inventory.AmountInStock(WardenEquipment.WaterId) == 0) return Watch.NoWater;
        // A Warden can answer from outside. Only the burn review can help
        // the player wait for a shorter trip to the water before lighting.
        return planningBurn && !ResponseWorkplace.InsidePost(worker, station.Workplace)
            ? Watch.WardenAway : Watch.Warden;
    }

    private static Watch WatchAt(FireGrid grid, int index, List<Range> ranges)
    {
        var (x, y, z) = grid.FromIndex(index);
        var cell = new Vector3Int(x, y, z);
        var watch = Watch.Outside;
        foreach (var range in ranges)
        {
            if (!Contains(range.Access, cell, range.Radius)) continue;
            if (range.Duty is Watch.Keeper or Watch.Warden) return range.Duty;
            // Prefer a staffed watch with a specific shortage to an empty post.
            if (range.Duty > watch) watch = range.Duty;
        }
        return watch;
    }

    internal string AlertKey(FireGrid grid, int cell, bool building = false) => WatchAt(grid, cell, ResponseRanges(null)) switch
    {
        Watch.Keeper => building ? "Wildfire.BuildingFire.Keeper" : "Wildfire.FireAlert.Keeper",
        Watch.Warden => building ? "Wildfire.BuildingFire.Warden" : "Wildfire.FireAlert.Warden",
        Watch.NoBrigade => building ? "Wildfire.BuildingFire.NoBrigade" : "Wildfire.FireBell.NoParticipation",
        Watch.NoCrew => building ? "Wildfire.BuildingFire.NoCrew" : "Wildfire.FireBell.NoCrew",
        Watch.NoBucketStorage => building ? "Wildfire.BuildingFire.NoBucketStorage" : "Wildfire.FireAlert.NoBucketStorage",
        Watch.NoWater => building ? "Wildfire.BuildingFire.NoWater" : "Wildfire.FireAlert.NoWater",
        Watch.Disconnected => building ? "Wildfire.BuildingFire.Disconnected" : "Wildfire.FireAlert.Disconnected",
        Watch.StationHot => building ? "Wildfire.BuildingFire.StationHot" : "Wildfire.FireAlert.StationHot",
        Watch.StationDamaged => building ? "Wildfire.BuildingFire.StationDamaged" : "Wildfire.FireAlert.StationDamaged",
        Watch.BellClosed => building ? "Wildfire.BuildingFire.BellClosed" : "Wildfire.FireAlert.BellClosed",
        Watch.BellDamaged => building ? "Wildfire.BuildingFire.BellDamaged" : "Wildfire.FireAlert.BellDamaged",
        Watch.BellHot => building ? "Wildfire.BuildingFire.BellHot" : "Wildfire.FireAlert.BellHot",
        Watch.NoKeeper => building ? "Wildfire.BuildingFire.NoKeeper" : "Wildfire.FireAlert.NoKeeper",
        Watch.KeeperOffDuty => building ? "Wildfire.BuildingFire.KeeperOffDuty" : "Wildfire.FireAlert.KeeperOffDuty",
        Watch.AwaitingKeeper => building ? "Wildfire.BuildingFire.AwaitingKeeper" : "Wildfire.FireAlert.AwaitingKeeper",
        Watch.StationClosed => building ? "Wildfire.BuildingFire.StationClosed" : "Wildfire.FireAlert.StationClosed",
        Watch.WardenOffDuty => building ? "Wildfire.BuildingFire.WardenOffDuty" : "Wildfire.FireAlert.WardenOffDuty",
        Watch.NoWarden => building ? "Wildfire.BuildingFire.Unstaffed" : "Wildfire.FireAlert.Unstaffed",
        _ => building ? "Wildfire.BuildingFire.Outside" : "Wildfire.FireAlert.Outside"
    };

    internal PlannedBurn Review(FireGrid grid, PlannedBurn plan,
        Func<FireBellStation, HashSet<Guid>, bool> hasPickup)
    {
        if (plan.Sites.Length == 0) return plan;
        var targets = plan.Sites.Select(site => site.Owner).ToHashSet();
        // A bank survey can visit many columns. Only run it once per staffed
        // bell covering a proposed spark, never for a routine live alert.
        bool CheckWater(FireBellStation bell)
        {
            var access = bell.Access.Accesses[0];
            foreach (var site in plan.Sites)
            {
                var (x, y, z) = grid.FromIndex(site.Cell);
                if (Contains(access, new Vector3Int(x, y, z), FireBellStation.ResponseRange))
                    return hasPickup(bell, targets);
            }
            return true;
        }
        var ranges = ResponseRanges(targets, CheckWater);
        int distant = 0, noPickup = 0, offDuty = 0, awaitingKeeper = 0, wardenAway = 0;
        int outside = 0, unstaffed = 0, noWater = 0, noBrigade = 0, noCrew = 0, disconnected = 0, noStorage = 0;
        foreach (var site in plan.Sites)
        {
            switch (WatchAt(grid, site.Cell, ranges))
            {
                case Watch.Outside: outside++; break;
                case Watch.Disconnected: disconnected++; break;
                case Watch.NoWarden or Watch.NoKeeper: unstaffed++; break;
                case Watch.WardenOffDuty or Watch.KeeperOffDuty: offDuty++; break;
                case Watch.AwaitingKeeper: awaitingKeeper++; break;
                case Watch.NoPickup: noPickup++; break;
                case Watch.NoWater: noWater++; break;
                case Watch.WardenAway: wardenAway++; break;
                case Watch.NoBrigade: noBrigade++; break;
                case Watch.NoCrew: noCrew++; break;
                case Watch.DistantCrew: distant++; break;
                case Watch.NoBucketStorage: noStorage++; break;
            }
        }
        return plan with
        {
            OutsideResponseRange = outside,
            SitesWithoutDistrict = disconnected,
            InRangeWithoutStaff = unstaffed,
            SitesOffDuty = offDuty,
            SitesAwaitingKeeper = awaitingKeeper,
            SitesWithoutBrigade = noBrigade,
            SitesWithoutBrigadeStaff = noCrew,
            SitesWithDistantCrew = distant,
            SitesWithoutBucketStorage = noStorage,
            SitesWithoutNearbyPickup = noPickup,
            SitesWithWardenAway = wardenAway,
            SitesWithoutWardenWater = noWater
        };
    }

    internal static IEnumerable<Vector3Int> Surfaces(StackableBlockService surfaces, Vector3Int size,
        Vector3 access, int radius)
    {
        foreach (var surface in surfaces.GetGroundOrStackableBlocks(Columns(access, size, radius), true))
            if (Contains(access, surface, radius)) yield return surface;
    }

    internal static bool Contains(Vector3 access, Vector3Int surface, int radius) =>
        new ResponseArea(access, radius).Contains(new Vector3(surface.x + .5f, surface.z, surface.y + .5f));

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
