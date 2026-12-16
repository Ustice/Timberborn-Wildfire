using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ApproachLocatorBench
{
    internal static void Run(VisualElement root)
    {
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.Route.TaintedSmoke"] = "Tainted {0}",
            ["Wildfire.Route.Smoke"] = "Smoke {0}",
            ["Wildfire.Route.Heat"] = "Heat {0}",
            ["Wildfire.Route.Flames"] = "Fire {0}"
        });

        var graph = new TerrainRoutes(new(9, 9, 5));
        var start = new Vector3(.5f, 1, 4.5f);
        var lane = Enumerable.Range(0, 7).Select(x => start + Vector3.right * x).ToArray();
        var board = new ResponseBoard();
        int fire = ResponseBoard.Grid.ToIndex(8, 4, 3);
        int head = ResponseBoard.Grid.ToIndex(3, 4, 2);
        int foot = ResponseBoard.Grid.ToIndex(3, 4, 1);
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        board.Air[head] = new WildfireTransportFieldState(0, 1, 2, 0, 0, false).Pack();
        var field = board.Field(new NativeResourceCoordinator(), graph.Connect(lane));
        var targets = new WardenTargetSelector(field);
        var moves = new List<Vector3>();
        var locator = new ApproachLocator(loc, field, moves.Add);
        var button = locator.Button;
        root.Add(button);
        void Click()
        {
            using var click = EventBase<NavigationSubmitEvent>.GetPooled();
            click.target = button;
            button.SendEvent(click);
        }

        var warden = targets.FindTarget(start, start);
        Require(warden.Reason == WardenResponseReason.NoSafeFire && warden.Obstruction != null,
            "Missing Warden obstacle");
        Require(!targets.TryFindVolunteerTarget(start, start, 16, out _, out var bell) &&
            bell == warden.Obstruction, "Volunteer missed the same obstacle");
        locator.Show(bell);
        Require(button.text == "Tainted 2" && button.style.display == DisplayStyle.Flex, "Wrong smoke or level");
        Click();
        Require(moves.Single() == new Vector3(3.5f, 2, 4.5f), "Did not visit the head cell");
        board.Air[head] = 0;
        board.Cells[foot] = PackedCell.Pack(0, 3, 0, 0, 0, 0);
        Click();
        Require(moves.Count == 1 && button.text == "Heat 1", "Chased an old plume");
        Click();
        Require(moves.Count == 2 && moves.Last() == lane[3], "Did not visit the hot foot cell");
        board.Cells[foot] = 0;
        Click();
        Require(moves.Count == 2 && button.style.display == DisplayStyle.None, "Kept a clear route marker");
        board.Air[head] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        locator.Show(warden.Obstruction);
        Require(button.text == "Smoke 2", "Missing clean smoke");
        board.Cells[fire] = 0;
        Click();
        Require(moves.Count == 2 && button.style.display == DisplayStyle.None, "Chased an extinguished target");
        var isolated = board.Field(new NativeResourceCoordinator(),
            graph.Connect(lane.Where((_, i) => i != 3)));
        var unreachable = new WardenTargetSelector(isolated);
        // Restore the flame on a disconnected graph. No path ever reached
        // the smoke, so neither crew can attribute this refusal to it.
        board.Cells[fire] = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        var missing = unreachable.FindTarget(start, start);
        Require(missing.Reason == WardenResponseReason.NoSafeFire && missing.Obstruction == null &&
            !unreachable.TryFindVolunteerTarget(start, start, 16, out _, out var absent) && absent == null,
            "Blamed smoke for a missing path");
        button.RemoveFromHierarchy();
        Debug.Log("BENCH route locator both crews, head and foot focus, hazard change, clearing and burnout");
    }
}
