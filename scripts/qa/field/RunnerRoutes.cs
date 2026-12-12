#if RUNNER_DRILL
using Timberborn.BlockSystem;
using Timberborn.BlockingSystem;
using Timberborn.Goods;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.Stockpiles;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

internal sealed record RunnerPlan(Inventory Source, Vector3 Tap, Vector3 Stand, int Tile, Wildfire.Core.BucketRoute Cost);

// Only the alarm and donor flag are fixtures. Resolve the water and both
// directions of the walk when a worker actually becomes available.
internal sealed class RunnerRoutes(GroveSite site, GroveFuel fuel, DistrictBuilding flag, WaterReserve reserve)
{
    private readonly List<PathCorner> corners = new();
    private readonly List<(int tile, BurningColumn column)> flames = new();

    internal static IEnumerable<Vector3> Accesses(EntityComponent entity)
    {
        var list = new List<Accessible>();
        entity.GetComponents(list);
        return list.Where(a => a.ValidAccessible && a.UnblockedSingleAccess.HasValue)
            .Select(a => a.UnblockedSingleAccess.Value).Distinct()
            .OrderBy(p => p.x).ThenBy(p => p.z).ThenBy(p => p.y);
    }

    private IEnumerable<EntityComponent> Stockpiles()
    {
        var district = flag.District;
        if (!district) yield break;
        var stocks = district.GetComponent<DistrictInventoryRegistry>().ActiveInventoriesWithStock("Water");
        foreach (var stock in stocks)
        {
            if (!IsSource(stock)) continue;
            yield return stock.GetComponent<EntityComponent>();
        }
    }

    internal bool IsSource(Inventory stock) =>
        stock && stock.Enabled && !stock.GetComponent<EntityComponent>().Deleted && flag.District &&
        stock.TryGetComponent(out Stockpile store) && store.Inventory == stock &&
        stock.TryGetComponent(out DistrictBuilding building) && building.District == flag.District;

    internal bool CanStore(Inventory tank) => IsSource(tank) &&
        tank.GetComponent<IInventoryValidator>() is { ValidInventory:true } &&
        tank.GetComponent<BlockableObject>() is { IsUnblocked:true } && tank.Takes("Water");

    internal (Inventory tank,Vector3 tap)? FindStorage(INavigationService nav,Vector3 start,GoodAmount amount)
    {
        if (!flag.District) return null;
        var timer=System.Diagnostics.Stopwatch.StartNew();
        int paths=0;
        var options=flag.District.GetComponent<DistrictInventoryRegistry>().ActiveInventoriesWithCapacity(amount.GoodId);
        (Inventory,Vector3)? best=null;
        float shortest=float.PositiveInfinity;
        var tanks=new List<Inventory>();
        foreach (var tank in options)
            if (CanStore(tank) && tank.HasUnreservedCapacity(amount)) tanks.Add(tank);
        foreach (var tank in tanks.OrderBy(t=>t.GetComponent<BlockObject>().Coordinates.x)
            .ThenBy(t=>t.GetComponent<BlockObject>().Coordinates.y).ThenBy(t=>t.GetComponent<BlockObject>().Coordinates.z))
        {
            foreach (var tap in Accesses(tank.GetComponent<EntityComponent>()))
            {
                paths++;
                if (Distance(nav,start,tap) is not float length || length>=shortest) continue;
                best=(tank,tap);
                shortest=length;
            }
        }
        Debug.Log(FormattableString.Invariant($"ROUTE storage tanks={tanks.Count} paths={paths} ms={timer.Elapsed.TotalMilliseconds:F3}"));
        return best;
    }

    internal bool StillBurning(int tile) => fuel[tile]?.Rate > 0;

    private IEnumerable<int> Neighbors(int target)
    {
        int width = site.Extent.Columns;
        if (target >= width) yield return target - width;
        if (target % width > 0) yield return target - 1;
        if (target % width < width - 1) yield return target + 1;
        if (target + width < site.Extent.Count) yield return target + width;
    }

    internal void ReadFire()
    {
        flames.Clear();
        for (int i = 0; i < site.Extent.Count; i++)
        {
            if (!(fuel[i]?.Rate > 0)) continue;
            var cell = site.Position(i);
            flames.Add((i, new BurningColumn(cell.x, cell.y)));
        }
    }

    private int Obstacle(Vector3 from, Vector3 to)
    {
        double nearest = double.PositiveInfinity;
        int blocked = -1;
        foreach (var (tile, column) in flames)
        {
            if (column.Entry(from.x, from.z, to.x, to.z) is not double entry || entry >= nearest) continue;
            nearest = entry;
            blocked = tile;
        }
        return blocked;
    }

    internal bool Clear(Vector3 from, Vector3 to) => Obstacle(from, to) < 0;

    internal float? Distance(INavigationService nav, Vector3 start, Vector3 end) =>
        Distance(nav, start, end, out _);

    private float? Distance(INavigationService nav, Vector3 start, Vector3 end, out int blocked)
    {
        blocked = -1;
        corners.Clear();
        if (!nav.FindPath(start, end, corners)) return null;
        float distance = 0;
        foreach (var corner in corners)
        {
            blocked = Obstacle(start, corner.Position);
            if (blocked >= 0) return null;
            distance += Vector3.Distance(start, corner.Position);
            start = corner.Position;
        }
        blocked = Obstacle(start, end);
        if (!nav.InStoppingProximity(start, end) || blocked >= 0) return null;
        return distance + Vector3.Distance(start, end);
    }

    private RunnerDetour pending;
    internal bool Searching => pending != null;

    // Keep native movement. Revalidate both legs before releasing the
    // stopped walker, then check again from the actual waypoint arrival.
    internal Vector3? ReturnPoint(INavigationService nav, Vector3 start, Vector3 end, int step)
    {
        if (pending != null && !pending.Matches(start, end)) pending = null;
        if (pending == null)
        {
            if (Distance(nav, start, end, out int blocked).HasValue) return end;
            if (blocked < 0) return null;
            pending = new RunnerDetour(this, site, nav, start, end, blocked);
        }
        if (!pending.Advance(step)) return null;
        var point = pending.Waypoint;
        pending = null;
        if (point is not Vector3 via || !Distance(nav, start, via).HasValue ||
            !Distance(nav, via, end).HasValue) return null;
        return via;
    }

    internal RunnerPlan Choose(INavigationService nav, Vector3 start, Vector3 home, int target)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        ReadFire();
        RunnerPlan best = null;
        int paths = 0;
        var alternatives = new List<(int tile, Vector3 point, float back)>();
        foreach (int tile in Neighbors(target))
        {
            var cell = site.Position(tile);
            if (!site.GroundAt(tile) || cell.z != site.Position(target).z) continue;
            var stand = new Vector3(cell.x + .5f, cell.z, cell.y + .5f);
            paths++;
            if (Distance(nav, stand, home) is float back) alternatives.Add((tile, stand, back));
        }
        var sources = Stockpiles().OrderBy(e => e.GetComponent<BlockObject>().Coordinates.x)
            .ThenBy(e => e.GetComponent<BlockObject>().Coordinates.y)
            .ThenBy(e => e.GetComponent<BlockObject>().Coordinates.z);
        foreach (var e in sources)
        {
            var stock = e.GetComponent<Stockpile>().Inventory;
            int free = stock.UnreservedAmountInStock("Water");
            bool allowed = reserve.CanRelease(free, 1);
            Debug.Log($"ROUTE supply at={e.GetComponent<BlockObject>().Coordinates} free={free} eligible={allowed}");
            if (!allowed) continue;
            foreach (var tap in Accesses(e))
            {
                paths++;
                if (Distance(nav, start, tap) is not float fetch) continue;
                foreach (var (tile, point, back) in alternatives)
                {
                    paths++;
                    if (Distance(nav, tap, point) is not float carry) continue;
                    var cost = new Wildfire.Core.BucketRoute(fetch, carry, back);
                    Debug.Log(FormattableString.Invariant($"ROUTE option tap={tap} tile={tile} fetch={fetch:R} carry={carry:R} home={back:R}"));
                    if (cost.FasterThan(best?.Cost)) best = new RunnerPlan(stock, tap, point, tile, cost);
                }
            }
        }
        Debug.Log(FormattableString.Invariant($"ROUTE selected tile={best?.Tile} tap={best?.Tap} paths={paths} ms={timer.Elapsed.TotalMilliseconds:F3}"));
        return best;
    }
}
#endif
