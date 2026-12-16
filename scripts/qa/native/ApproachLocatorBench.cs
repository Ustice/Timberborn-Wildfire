using Timberborn.CameraSystem;
using Timberborn.MapStateSystem;
using Timberborn.WorkSystem;
using Timberborn.Buildings;
using Wildfire.Timberborn.FireBell;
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
            ["Wildfire.FireBell.AllowTank"] = "Use backup",
            ["Wildfire.FireBell.TankHelp"] = "Keep half",
            ["Wildfire.FireBell.Volunteers"] = "Volunteers",
            ["Wildfire.FireBell.Keepers"] = "Keepers {0}/{1}",
            ["Wildfire.FireBell.NoApproach"] = "Need safe path",
            ["Wildfire.FireBell.NoShore"] = "Need water",
            ["Wildfire.FireBell.Participants"] = "Participants {0}",
            ["Wildfire.FireBell.Coverage"] = "Range {0} crew {1}",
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
        var bell = targets.FindVolunteerAim(start, start, 16)?.Obstruction;
        Require(bell == warden.Obstruction, "Volunteer missed the same obstacle");
        CheckBell(root, loc, field, bell.Value);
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
            unreachable.FindVolunteerAim(start, start, 16) == null,
            "Blamed smoke for a missing path");
        button.RemoveFromHierarchy();
        Debug.Log("BENCH route locator both crews, head and foot focus, hazard change, clearing and burnout");
    }

    // Bind the actual fragment and CameraService with a supplied station
    // report. A selected station can change messages without being reselected.
    private static void CheckBell(VisualElement root, ILoc loc, FireSafetyField field, BlockedApproach report)
    {
        var map = new MapSize(null, null);
        Set(map, "<TerrainSize>k__BackingField", new Vector3Int(9, 9, 5));
        var camera = Empty<CameraService>();
        Set(camera, "_mapSize", map);
        var spec = typeof(CameraService).Assembly.GetType("Timberborn.CameraSystem.CameraServiceSpec", true);
        Set(camera, "_cameraServiceSpec", Activator.CreateInstance(spec, true));
        var crew = new FireBellMobilization(null, field, new WardenTargetSelector(field), null, null,
            new NativeResourceCoordinator());
        var host = new GameObject("Bell panel");
        var fragment = new FireBellPreparationFragment(loc, crew, field, camera);
        var panel = fragment.InitializeFragment();
        root.Add(panel);
        try
        {
            var station = new FireBellStation(crew) { Standby = BellStandby.NoApproach, Obstruction = report };
            var workplace = Empty<Workplace>();
            BindWithLookups(host, new[] { typeof(FireBrigadeWorkplace) }, station, workplace, Empty<PausableBuilding>());
            Set(workplace, "_assignedWorkers", new List<Worker> { Empty<Worker>() });
            Set(workplace, "_workplaceSpec", new WorkplaceSpec { MaxWorkers = 1 });
            Set(station, "<Workplace>k__BackingField", workplace);
            Set(station, "<Finished>k__BackingField", true);
            workplace.EnableComponent();
            fragment.ShowFragment(station);
            var tank = panel.Q<Toggle>("Wildfire.FireBell.AllowTank");
            var caption = tank.Q<Label>();
            Require(caption?.text == tank.text && caption.style.color.value.grayscale < .2f &&
                caption.style.color.value.a == 1 && caption.style.whiteSpace == WhiteSpace.Normal,
                "Unreadable backup policy caption");
            Require(!tank.value && !station.AllowTankWater, "Tank access should start disabled");
            Require(panel.Query<Label>().ToList().Any(l => l.text == "Keep half" &&
                l.style.display == DisplayStyle.Flex), "Backup policy was hidden before consent");
            tank.value = true;
            Require(station.AllowTankWater, "Could not enable backup supply");
            fragment.ClearFragment();
            fragment.ShowFragment(station);
            Require(tank.value, "Changing selection reset tank permission");
            tank.value = false;
            Require(!station.AllowTankWater, "Could not revoke tank permission");
            var show = panel.Q<Button>("WildfireBlockedApproach");
            Require(show.style.display == DisplayStyle.Flex && show.text == "Tainted 2", "Bell did not offer a location");
            using var click = EventBase<NavigationSubmitEvent>.GetPooled();
            click.target = show;
            show.SendEvent(click);
            Require(camera.Target == new Vector3(3.5f, 2, 4.5f), $"Wrong camera target {camera.Target}");
            station.Obstruction = null;
            fragment.UpdateFragment();
            Require(show.style.display == DisplayStyle.None, "Unchanged status held a stale location");
            station.Obstruction = report;
            station.Standby = BellStandby.NoShore;
            fragment.UpdateFragment();
            Require(show.style.display == DisplayStyle.None, "Blamed smoke for missing water");
            Debug.Log($"BENCH Bell route camera {camera.Target}, stale and unrelated hints hidden");
        }
        finally
        {
            panel.RemoveFromHierarchy();
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
