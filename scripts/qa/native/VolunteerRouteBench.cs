using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class VolunteerRouteBench
{
    internal static void Run()
    {
        ThroughWater();
        FromWater();
        Debug.Log("BENCH bell via water, second throwing position, blocked bank and return of the direct path");
    }

    private static void ThroughWater()
    {
        // The only throwing position is at the east end. The water is two
        // rows away from the smoke. Its bank joins the two ends of the road.
        var board = new ResponseBoard();
        var graph = new TerrainRoutes(new(9, 9, 5));
        var lane = Enumerable.Range(0, 7).Select(x => At(x, 4));
        var water = Enumerable.Range(1, 5).Select(x => At(x, 6));
        var resources = new NativeResourceCoordinator();
        var field = board.Field(resources,
            graph.Connect(lane.Concat(water).Append(At(1, 5)).Append(At(5, 5))));
        var selector = new WardenTargetSelector(field);
        int cell = ResponseBoard.Grid.ToIndex(8, 4, 3);
        board.Cells[cell] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Smoke(board, 3, 4, true);
        var home = At(0, 4);
        var bank = At(3, 6);
        var start = selector.FindVolunteerAim(home, home, 16);
        Require(start is { Obstruction: not null } && start.Value.Approach == At(6, 4),
            "Missing the blocked preview");
        var routes = new VolunteerRoutes();
        var options = new[] { (new Vector3Int(3, 7, 1), bank) };
        var pick = routes.Plan(field, home, start.Value, options).Single();
        Require(pick.Pickup == bank && pick.Approach == At(6, 4) && routes.Obstruction == null &&
            field.SafeRoute(home, bank) && field.SafeRoute(bank, pick.Approach) && !field.SafeRoute(home, pick.Approach),
            "Rejected a safe trip via water");
        // Four nearer banks have water but the plume blocks one leg
        // of every trip. Only the fifth bank has a safe side road.
        var crowded = new[] { 1, 2, 4, 5 }
            .Select(x => (new Vector3Int(x, 3, 1), At(x, 4))).Concat(options);
        int inspected = 0;
        var first = routes.Plan(field, home, start.Value, crowded, (_, _) => { inspected++; return true; }).ToArray();
        Require(inspected == 4, $"Inspected {inspected} sites with a blocked preview");
        Require(first.Length == 0, "The four nearer banks should all be cut off by smoke");
        Require(!routes.Plan(field, home, start.Value, crowded, (_, _) => true).Any(),
            "Paused survey advanced the preview");
        Set(resources, "<FieldRevision>k__BackingField", 1L);
        var second = routes.Plan(field, home, start.Value, crowded, (_, _) => true).ToArray();
        Require(second.Length == 1 && second[0].Pickup == bank,
            "A second survey repeated the same four unsafe routes and missed the only safe bank");
        // The four nearer columns can run dry between surveys. A
        // continuation must not skip the only remaining source.
        Set(resources, "<FieldRevision>k__BackingField", 2L);
        Require(!routes.Plan(field, home, start.Value, crowded).Any(), "Missing the new first pass");
        Set(resources, "<FieldRevision>k__BackingField", 3L);
        Require(routes.Plan(field, home, start.Value, options).Any(), "Skipped the only remaining bank after drawdown");
        // An untested route still has to check live intake permission.
        routes = new VolunteerRoutes();
        Require(!routes.Plan(field, home, start.Value, crowded).Any(), "Expected a blocked first pass");
        Set(resources, "<FieldRevision>k__BackingField", 4L);
        Require(!routes.Plan(field, home, start.Value, crowded, (input, _) => input.y != 7).Any(),
            "Used an intake that closed before the second survey");
        Set(resources, "<FieldRevision>k__BackingField", 5L);
        bool Usable(Vector3Int input, Vector3 _) => input.y == 7;
        Require(routes.Plan(field, home, start.Value, crowded, Usable).Single().Pickup == bank,
            "Occupied water used up the preview before the open bank");
        Smoke(board, 5, 5, true);
        Require(!routes.Plan(field, home, start.Value, options).Any() &&
            routes.Obstruction?.Inspect(field) is { X: 5, Y: 5, Z: 2 }, "Missing the actual second-leg hazard");
        Smoke(board, 5, 5, false);
        Smoke(board, 1, 5, true);
        Require(!routes.Plan(field, home, start.Value, options).Any(), "Crossed smoke on the way to water");
        Smoke(board, 1, 5, false);
        Smoke(board, 3, 4, false);
        Require(selector.FindVolunteerAim(home, home, 16) is { Obstruction: null }, "Failed to clear the preview");
    }

    private static void FromWater()
    {
        // A worker on the road can reach the east stop. A full bucket
        // cannot get there from the west bank, but can reach the same fire.
        var board = new ResponseBoard();
        var graph = new TerrainRoutes(new(9, 9, 5));
        var road = Enumerable.Range(4, 5).Select(x => At(x, 2));
        var lane = Enumerable.Range(4, 5).Select(x => At(x, 4));
        var field = board.Field(new NativeResourceCoordinator(),
            graph.Connect(road.Concat(lane).Append(At(4, 3)).Append(At(8, 3))));
        var selector = new WardenTargetSelector(field);
        int cell = ResponseBoard.Grid.ToIndex(6, 4, 3);
        board.Cells[cell] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        Smoke(board, 5, 4, true);
        var home = At(6, 2);
        var target = selector.FindVolunteerAim(home, home, 16).Value;
        var bank = At(4, 4);
        Require(target.Approach == At(8, 4) && !target.Obstruction.HasValue &&
            field.SafeRoute(home, bank) && !field.SafeRoute(bank, target.Approach), "Expected a blocked walk only from the bank");
        var routes = new VolunteerRoutes();
        var west = (new Vector3Int(3, 4, 1), bank);
        var pick = routes.Plan(field, home, target, new[] { west }).Single();
        Require(pick.Approach == bank && routes.Obstruction == null && WardenTargetSelector.InReach(target.Center, bank),
            "Missing the safer throw from the west");
        var occupied = (new Vector3Int(4, 5, 1), bank);
        var alternate = routes.Plan(field, home, target, new[] { occupied, west },
            (input, _) => input == west.Item1).Single();
        Require(alternate.Input == west.Item1 && alternate.Approach == bank,
            "A blocked intake hid an available one at the same throwing position");
        var east = (new Vector3Int(8, 5, 1), At(8, 4));
        var preferred = routes.Plan(field, home, target, new[] { west, east }).First();
        Require(preferred.Input == east.Item1 && preferred.Approach == target.Approach && routes.Obstruction == null,
            "An alternate took priority over an open route");
    }

    private static Vector3 At(int x, int y) => new(x + .5f, 1, y + .5f);

    private static void Smoke(ResponseBoard board, int x, int y, bool present) =>
        board.Air[ResponseBoard.Grid.ToIndex(x, y, 2)] =
            present ? new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack() : 0;
}
