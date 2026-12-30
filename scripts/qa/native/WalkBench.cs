using Timberborn.WalkingSystem;
using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// The route is supplied. Walker still owns event order, destination, bounds
// and the PathFollower. StopMoving calls into real Unity model transforms.
internal static class WalkBench
{
    internal static void Run()
    {
        CheckShoreRoutes();
        CheckSupplyTrip();
        CheckIdleRefuge();
        VolunteerRouteBench.Run();
        ShoreInputBench.Run();
        TankPickupBench.Run();
        CheckCorner(new(1.5f, 1, 1.5f), new Diagonal(new(3.3f, 1, 3.26f)), hazardX: 2);
        CheckCorner(new(1.5f, 1, 2.5f), new Diagonal(new(2.5f, 1, 1.5f), new(2, 1, 2)), hazardX: 1);
        CheckCorner(new(2.5f, 1.5f, 2.5f), new Diagonal(new(1.5f, 2.5f, 1.5f), new(2, 2, 2)), hazardX: 2);
        CheckRemainingWalk();
        var host = new GameObject("Walker");
        try
        {
            var rig = new WalkRig(host);
            var walker = rig.Walker;
            var mover = rig.Mover;
            var follower = walker.PathFollower;
            var model = rig.Model;
            model.localPosition = Vector3.right * .1f;
            model.rotation = Quaternion.Euler(30, 65, 0);
            var owned = new TimberbornOwnedWalker(walker, mover);
            var route = new WalkRig.Route(4);
            int callbacks = 0;
            walker.StartedNewPath += (_, _) =>
            {
                callbacks++;
                Require(owned.CurrentDestination == null, "Destination already published in path callback");
                owned.RejectRoute();
                Require(!mover.Enabled && walker.PathCorners.Count == 2, "Rejected route must retain path until GoTo returns");
            };
            var position = host.transform.position;
            walker.GoTo(route);
            Require(callbacks == 1 && ReferenceEquals(owned.CurrentDestination, route) && !mover.Enabled,
                "GoTo did not leave the rejected route paused");
            var access = global::Wildfire.Timberborn.Beavers.Emergency.CarryEmergencyBehaviorAccess.CreateVerified();
            var remaining = access.ReadRemainingPath(follower);
            Require(remaining.Count == 1 && remaining[0].Position == position + Vector3.right * 4,
                "Route inspection omitted the next corner or included the starting point");
            owned.Stop();
            Require(access.ReadRemainingPath(follower) == null, "Stopped follower retained an active path");
            Require(walker.Stopped() && owned.CurrentDestination == null && !mover.Enabled &&
                model.localPosition == Vector3.zero && Quaternion.Angle(model.rotation, Quaternion.Euler(0, 65, 0)) < .1f,
                "Native movement stop failed to clear path and reset animation");
            owned.ReleasePause();
            walker.Tick();
            mover.Tick();
            Require(mover.Enabled && host.transform.position == position, "Late mover advanced after stop");
            mover.DisableComponent();
            owned.Stop();
            owned.ReleasePause();
            Require(!mover.Enabled, "Released a pause owned by another component");
            Debug.Log("BENCH route rejected during callback, walker and animation stopped, external pause preserved");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void CheckIdleRefuge()
    {
        var board = new ResponseBoard();
        var field = board.Field(new Wildfire.Timberborn.Resources.NativeResourceCoordinator(), new FlatNavigation());
        var start = new Vector3(4.5f, 1, 4.6f);
        int plume = ResponseBoard.Grid.ToIndex(3, 5, 1);
        board.Air[plume] = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
        Require(field.SafePosition(start) && !field.CanWait(start), "Expected walkable smoke exposure");
        Require(field.TryFindRefuge(start, out var next, out var bend) && bend == null &&
            field.CanWait(next) && field.SafeRoute(start, next) && Vector3.Distance(start, next) <= 2.5f,
            "Rejected wander left the beaver breathing smoke despite a nearby clear stop");
        Require(!field.TryFindRefuge(next, out _, out _), "A sheltered wanderer kept retreating");

        // Even when every tile is walkable, a blanket of steam offers no relief.
        Array.Fill(board.Air, new WildfireTransportFieldState(7, 0, 0, 0, 0, false).Pack());
        Require(!field.TryFindRefuge(start, out _, out _), "A wanderer moved between equally exposed spots");
        board.Cells[ResponseBoard.Grid.ToIndex(4, 4, 1)] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Require(field.TryFindRefuge(start, out next, out _) && field.SafePosition(next),
            "Steam prevented escape from immediate fire");
        Debug.Log("BENCH idle retreat prioritizes fire and finds breathable stops after a rejected walk");
    }

    private static void CheckSupplyTrip()
    {
        var board = new ResponseBoard();
        var navigation = new FlatNavigation();
        var field = board.Field(new Wildfire.Timberborn.Resources.NativeResourceCoordinator(), navigation);
        var start = new Vector3(1.5f, 1, 1.5f);
        var water = Door(7.5f, 1.5f);
        var tower = Door(7.5f, 7.5f);
        int fire = ResponseBoard.Grid.ToIndex(4, 1, 1);
        int smoke = ResponseBoard.Grid.ToIndex(7, 4, 2);
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Require(!field.SafeSupplyTrip(start, water, tower, out var blocked) &&
            blocked == new WalkPoint(4.5, 1.5, 1), "Refill missed the flames on the way to water");
        board.Cells[fire] = 0;
        board.Air[smoke] = new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack();
        Require(!field.SafeSupplyTrip(start, water, tower, out blocked) &&
            blocked == new WalkPoint(7.5, 4.5, 1), "Refill missed toxic smoke on the return leg");
        var recall = new Vector3(7.5f, 1, 1.5f);
        Require(field.EntryObstruction(recall, recall, tower) == blocked,
            "A recalled operator missed the same smoke without a water order");
        var access = new Vector3(7.5f, 1, 4.5f);
        Require(field.EntryObstruction(access, new Vector3(8.4f, 1, 4.5f), tower) == blocked,
            "A safe worker stepped back through a hazardous access");
        Require(field.EntryObstruction(access, access, tower) == null,
            "A worker already in smoke was asked to wait there");
        var disconnected = Door(10.5f, 7.5f);
        Require(field.EntryObstruction(access, recall, disconnected) == null,
            "A hazardous access turned a missing route into a blocked trip");
        int ahead = ResponseBoard.Grid.ToIndex(7, 6, 1);
        board.Cells[ahead] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Require(field.EntryObstruction(access, access, tower) == new WalkPoint(7.5, 6.5, 1),
            "Escaping the first smoke missed the fire ahead");
        Require(field.WaitingSpot(access, null) == new Vector3(8.5f, 1, 4.5f),
            "Smoke stranded the operator despite a clear side exit");
        board.Cells[ahead] = 0;
        // The operator has finished eating inside a different building.
        // The entrance is safe, but standing still in the building is not.
        var diner = new Vector3(5.5f, 1, 1.5f);
        int hot = ResponseBoard.Grid.ToIndex(5, 1, 1);
        Require(field.WaitingSpot(diner, recall) == null, "A safe indoor wait was interrupted");
        board.Cells[hot] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Require(field.WaitingSpot(diner, recall) == recall, "The operator waited in fire behind a safe exit");
        board.Cells[hot] = 0;
        int plume = ResponseBoard.Grid.ToIndex(6, 2, 1);
        board.Air[plume] = new WildfireTransportFieldState(0, 7, 0, 0, 0, false).Pack();
        Require(field.WaitingSpot(recall, null) == new Vector3(8.5f, 1, 1.5f),
            "A passable entrance left the operator breathing smoke");
        // A carrier stops between tile centers. Smoke near the blocked delivery
        // reaches the carrier from a diagonal tile, even with a safe foot and head.
        var carrier = new Vector3(7.5f, 1, 1.9f);
        board.Air[plume] = new WildfireTransportFieldState(0, 7, 5, 0, 0, false).Pack();
        Require(field.SafePosition(carrier) && !field.SafeRoute(carrier, tower.Accesses.Single()),
            "The waiting carrier must have safe footing and a blocked delivery");
        var side = new Vector3(8.5f, 1, 1.5f);
        Require(field.WaitingSpot(carrier, null) == side && field.WaitingSpot(side, null) == null,
            "The carrier needs one short move away from the smoke");
        board.Air[plume] = 0;
        Require(field.WaitingSpot(recall, null) == null, "The operator kept moving in clean air");
        var report = new BlockedApproach(null, blocked.Value);
        Require(report.Inspect(field) == new RouteHazardSite(7, 4, 2, RouteHazard.TaintedSmoke),
            "Refill reported smoke at the wrong height");
        board.Air[smoke] = 0;
        Require(field.SafeSupplyTrip(start, water, tower, out blocked) && blocked == null && report.Inspect(field) == null,
            "Clear refill route did not reopen");
        Require(field.EntryObstruction(recall, recall, tower) == null, "Operator kept waiting after the crossing cleared");
        Require(field.EntryObstruction(recall, recall, disconnected) == null,
            "A missing road held the operator for a nonexistent fire hazard");
        Require(!field.SafeSupplyTrip(start, water, disconnected, out blocked) && blocked == null,
            "Disconnected entrance identified as a fire hazard");
        Debug.Log("BENCH refill checks both walks and resumes when clear");

        Accessible Door(float x, float z)
        {
            var door = new Accessible(navigation);
            Set(door, "_accesses", new List<Vector3> { new(x, 1, z) });
            door.EnableComponent();
            return door;
        }
    }

    private static void CheckShoreRoutes()
    {
        Vector3 home = new(1, 0, 1), fire = new(8, 0, 1);
        Vector3 near = new(2, 0, 1), across = new(6, 0, 2), blocked = new(3, 0, 1);
        int queries = 0;
        double? Measure(Vector3 from, Vector3 to)
        {
            queries++;
            if (from == blocked) return null;
            if (from == near) return 12;
            return Vector3.Distance(from, to);
        }
        var columns = new[] { (Vector3Int.zero, near), (Vector3Int.right, across),
            (Vector3Int.up, blocked), (Vector3Int.forward, across) };
        Func<Vector3, bool> Reach(Vector3 flame) => point => WardenTargetSelector.InReach(flame, point);
        var order = VolunteerRoutes.Rank(columns, home, fire, Reach(fire + Vector3.right),
            s => Measure(home, s), b => Measure(b.Pickup, fire)).ToArray();
        Require(order.Length == 3 && order[0].Input == Vector3Int.right && order[1].Input == Vector3Int.forward &&
            order[2].Pickup == near && queries == 6, "Shore ordering or shared approach failed");
        // Direct bank is five tiles from home. Via the earlier bank the trip
        // to the fallback is six tiles. Including the needless return leg
        // in even the straight-line bound would choose the earlier bank.
        Vector3 bank = new(5, 0, 4), fallback = new(7, 0, 1), flame = new(6, 0, 3);
        var options = new[] { (Vector3Int.zero, near), (Vector3Int.right, bank) };
        double? Walk(Vector3 a, Vector3 b) => Vector3.Distance(a, b);
        var winner = VolunteerRoutes.Rank(options, home, fallback, Reach(flame),
            s => Walk(home, s), b => Walk(b.Pickup, fallback)).First();
        Require(winner.Pickup == bank, "Bank in throwing reach lost to an unnecessary second walk");
        var elevated = VolunteerRoutes.Rank(options, home, fallback + Vector3.up, Reach(flame + 3 * Vector3.up),
            s => Walk(home, s), b => Walk(b.Pickup, fallback + Vector3.up)).First();
        Require(elevated.Pickup == near, "Unreachable height received a bank throw");
        double? Unsafe(Vector3 a, Vector3 b) => a == bank ? null : Walk(a, b);
        var safe = VolunteerRoutes.Rank(options, home, fallback, Reach(flame),
            s => Unsafe(home, s), b => Unsafe(b.Pickup, fallback)).ToArray();
        Require(safe.Length == 1 && safe[0].Pickup == near, "Unsafe fallback was offered");
        Debug.Log("BENCH shorter complete water route won, blocked path skipped, duplicate footing measured once");
    }

    // A newly burning tile behind a moving worker is part of PathCorners,
    // but no longer part of the journey. The next corner must still be safe.
    private static void CheckRemainingWalk()
    {
        var resources = new Wildfire.Timberborn.Resources.NativeResourceCoordinator();
        using var carrier = new WaterCarrier(resources);
        var board = new ResponseBoard();
        var driver = new TimberbornFireWalkDriver(carrier.Equipment, board.Field(resources));
        var rig = carrier.Movement;
        var actor = rig.Model.parent;
        actor.position = new Vector3(1.5f, 1, 1.5f);
        carrier.Speed();
        rig.Walker.GoTo(new WalkRig.Route(7.5f));
        for (int tick = 0; tick < 20 && actor.position.x < 3; tick++)
        {
            rig.Walker.Tick();
            rig.Mover.Tick();
        }
        Require(actor.position.x >= 3 && actor.position.x < 6, "Missing a partly walked route");
        ushort burning = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        board.Cells[ResponseBoard.Grid.ToIndex(1, 1, 1)] = burning;
        Require(!driver.IsInstalledPathSafe(false) && driver.IsRemainingPathSafe(false),
            "A past hazard sent the walker back to the start");
        board.Cells[ResponseBoard.Grid.ToIndex(6, 1, 1)] = burning;
        Require(!driver.IsRemainingPathSafe(false), "Ignored fire on the rest of the walk");
        driver.Stop();
        Require(!driver.IsRemainingPathSafe(false), "Stopped walk looked safe to reuse");
        driver.ReleasePause();
    }

    private sealed class Diagonal : IDestination
    {
        private readonly Vector3 _end;
        internal Vector3? Waypoint { get; }

        internal Diagonal(Vector3 end, Vector3? waypoint = null) => (_end, Waypoint) = (end, waypoint);

        public bool FindPath(Vector3 start, List<PathCorner> corners, out float distance)
        {
            distance = Vector3.Distance(start, _end);
            corners.Add(new PathCorner(start, 1, 1));
            if (Waypoint is { } point) corners.Add(new PathCorner(point, 1, 1));
            corners.Add(new PathCorner(_end, 1, 1));
            return true;
        }
    }

    private static void CheckCorner(Vector3 start, Diagonal route, int hazardX)
    {
        using var carrier = new WaterCarrier(new Wildfire.Timberborn.Resources.NativeResourceCoordinator());
        var rig = carrier.Movement;
        var host = rig.Model.parent.gameObject;
        host.transform.position = start;
        carrier.Speed();
        var walker = rig.Walker;
        var owned = new TimberbornOwnedWalker(walker, rig.Mover);
        var grid = new FireGrid(5, 5, 4);
        var cells = new ushort[grid.CellCount];
        var field = new FireFieldObservation(5, 5, 4, cells, new uint[grid.CellCount]);
        int corner = grid.ToIndex(hazardX, 1, 1);
        cells[corner] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        int callbacks = 0;
        walker.StartedNewPath += (_, _) =>
        {
            callbacks++;
            if (!FireSafetyField.CheckInstalledPath(field, host.transform.position, walker.PathCorners, false, out _))
                owned.RejectRoute();
        };
        walker.GoTo(route);
        Require(route.Waypoint is null || walker.PathCorners.Count == 3, "Walker dropped the middle waypoint");
        Require(callbacks == 1 && !rig.Mover.Enabled, "Corner crossing was admitted, start=" + start);
        owned.Stop();
        owned.ReleasePause();
        walker.Tick();
        rig.Mover.Tick();
        Require(host.transform.position == start && walker.Stopped(), "Moved into a rejected crossing");
        cells[corner] = 0;
        walker.GoTo(route);
        Require(callbacks == 2 && rig.Mover.Enabled, "Clear route still blocked");
        var follower = walker.PathFollower;
        Require(FireSafetyField.CheckRemainingPath(field, start, follower, false), "Clear remaining route rejected");
        cells[corner] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Require(!FireSafetyField.CheckRemainingPath(field, start, follower, false), "Missed new fire on the remaining route");
        cells[corner] = 0;
        walker.Tick();
        rig.Mover.Tick();
        Require(host.transform.position != start, "Walker failed to move after the route cleared");
        Debug.Log("BENCH burning corner rejected before motion, same route usable after clearing, start=" + start);
    }
}
