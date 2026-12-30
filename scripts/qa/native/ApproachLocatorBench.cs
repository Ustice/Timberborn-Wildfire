using Timberborn.Common;
using Timberborn.CameraSystem;
using Timberborn.UILayoutSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.InventorySystem;
using Timberborn.EnterableSystem;
using Timberborn.GameDistricts;
using Timberborn.StatusSystem;
using Timberborn.Navigation;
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
            ["Wildfire.FireBell.TankSurplus"] = "Spare tanks {0}",
            ["Wildfire.FireBell.TankHot"] = "Hot tank",
            ["Wildfire.FireBell.TankDamaged"] = "Damaged tank",
            ["Wildfire.FireBell.ShowClosedTank"] = "Closed {0}/{1}",
            ["Wildfire.FireBell.NoTankSurplus"] = "No spare water",
            ["Wildfire.FireBell.Volunteers"] = "Volunteers",
            ["Wildfire.Brigade.Keeper"] = "Keeper at post",
            ["Wildfire.Brigade.KeeperAway"] = "Keeper away",
            ["Wildfire.Brigade.KeeperDisconnected"] = "Keeper disconnected",
            ["Wildfire.Brigade.KeeperPaused"] = "Keeper paused",
            ["Wildfire.Brigade.KeeperOffDuty"] = "Keeper off duty",
            ["Wildfire.Brigade.KeeperHot"] = "Keeper heat",
            ["Wildfire.Brigade.KeeperDamaged"] = "Keeper damage",
            ["Wildfire.FireBell.Keepers"] = "Keepers {0}/{1}",
            ["Wildfire.FireBell.NoApproach"] = "Need safe path",
            ["Wildfire.FireBell.Hot"] = "Unsafe heat",
            ["Wildfire.FireBell.Damaged"] = "Fire damage",
            ["Wildfire.FireBell.Returning"] = "Heading back",
            ["Wildfire.FireBell.ReturningWithWater"] = "Returning with water",
            ["Wildfire.Brigade.Blocked.TaintedSmoke"] = "Toxic smoke blocked a throw",
            ["Wildfire.FireBell.Disconnected"] = "Path missing",
            ["Wildfire.FireBell.OffDuty"] = "Shift ended",
            ["Wildfire.FireBell.NoKeeper"] = "Vacant",
            ["Wildfire.FireBell.AwaitingKeeper"] = "On the way",
            ["Wildfire.FireBell.NoShore"] = "Need water",
            ["Wildfire.FireBell.Staffed"] = "Workplaces {0}/{1}",
            ["Wildfire.FireBell.Participants"] = "Participants {0}",
            ["Wildfire.FireBell.Returns"] = "Returns {0}/{1}",
            ["Wildfire.FireBell.Coverage"] = "Range {0} crew {1}",
            ["Wildfire.FireBell.CheckBank"] = "Find bank",
            ["Wildfire.FireBell.ShowVolunteer"] = "Show volunteer",
            ["Wildfire.ShowFire.One"] = "Show fire · 1 tile burning",
            ["Wildfire.ShowFire.Many"] = "Show fire · {0} tiles burning",
            ["Wildfire.Route.TaintedSmoke"] = "Tainted {0}",
            ["Wildfire.Route.Smoke"] = "Smoke {0}",
            ["Wildfire.Route.Heat"] = "Heat {0}",
            ["Wildfire.Route.Flames"] = "Fire {0}"
        });

        CheckBurningTiles(root, loc);
        CheckFrontage();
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
        var (camera, levels, focus) = CreateCamera(root);
        var locator = new ApproachLocator(loc, field, focus);
        VisualElement Outline() => root.Q("WildfireBlockedTile");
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
        var overhead = new Vector3(3.5f, 2, 4.5f);
        Require(camera.Target == overhead && levels.MaxVisibleLevel == 2 &&
            Outline()?.pickingMode == PickingMode.Ignore, "Did not mark the head cell");
        levels.SetMaxVisibleLevel(1);
        locator.Show(bell);
        Require(Outline() == null && levels.MaxVisibleLevel == 1, "Kept a hidden marker or raised the cutaway");
        Click();
        Require(Outline() != null, "Did not mark the cell on the next visit");
        board.Air[head] = 0;
        board.Cells[foot] = PackedCell.Pack(0, 3, 0, 0, 0, 0);
        Click();
        Require(camera.Target == overhead && button.text == "Heat 1" && Outline() == null, "Chased an old plume");
        Click();
        Require(camera.Target == lane[3] && Outline() != null, "Did not visit the hot foot cell");
        board.Cells[foot] = 0;
        Click();
        Require(Outline() == null && button.style.display == DisplayStyle.None, "Kept a clear route marker");
        board.Air[head] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        locator.Show(warden.Obstruction);
        Require(button.text == "Smoke 2", "Missing clean smoke");
        board.Cells[fire] = 0;
        Click();
        Require(camera.Target == lane[3] && Outline() == null && button.style.display == DisplayStyle.None,
            "Chased an extinguished target");
        // The same smoke can still block an operator bringing water back.
        locator.Show(new BlockedApproach(null, FireSafetyField.Point(lane[3])));
        Click();
        Require(camera.Target == overhead && button.text == "Smoke 2" && Outline() != null,
            "Missed a refill hazard after the last fire went out");
        locator.Show(null);
        Require(Outline() == null && button.style.display == DisplayStyle.None,
            "Kept the refill hazard after the operator found another supply");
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

    // A high shelf burns above a single eastbound lane. Its 32
    // nearest flames have no throwing position. Only the far end is low
    // enough for a worker on the lane to reach.
    private static void CheckFrontage()
    {
        CheckChangingFire();
        var board = new ResponseBoard();
        var grid = ResponseBoard.Grid;
        var resources = new NativeResourceCoordinator();
        var start = new Vector3(.5f, 1, 4.5f);
        var lane = Enumerable.Range(0, 7).Select(x => start + Vector3.right * x);
        ushort flame = PackedCell.Pack(8, 10, 3, 0, 1, 4);
        board.LightHighShelf(eastbound: true);
        int far = grid.ToIndex(8, 4, 3);
        board.Cells[far] = flame;
        var field = board.Field(resources, new TerrainRoutes(new(9, 9, 5)).Connect(lane));
        var targets = new WardenTargetSelector(field);
        var history = new WardenApproaches();
        var search = new FireTargetSearch();
        for (long revision = 0; revision <= 1; revision++)
        {
            Set(resources, "<FieldRevision>k__BackingField", revision);
            for (int i = 0; i < 2; i++)
            {
                var warden = targets.FindTarget(start, start, history);
                var volunteer = targets.FindVolunteerAim(start, start, 16, search);
                Debug.Log($"BENCH frontage rev={revision} pass={i} warden={warden.Reason} volunteer={volunteer?.CellIndex} far={far}");
                if (revision == 0)
                    Require(warden.Reason == WardenResponseReason.NoSafeFire && volunteer == null,
                        "A repeat survey skipped the search limit");
                else
                    Require(warden.Reason == WardenResponseReason.None && warden.Target.CellIndex == far &&
                        volunteer?.CellIndex == far, "Near cliffs hid a reachable flame from the next survey");
            }
        }
    }

    private static void CheckChangingFire()
    {
        // Ties at both boundaries. Losing the first 32 cells must not
        // skip the next 32. If the last cells go out, retry nearby now.
        var search = new FireTargetSearch();
        var fires = Enumerable.Range(0, 66).Select(i => (Index: i, Position: Vector3.right)).ToList();
        int[] Survey(long revision, float start = 0) =>
            search.Survey(fires, Vector3.right * start, Vector3.zero, revision, 16).Select(f => f.Index).ToArray();
        Require(Survey(1).SequenceEqual(Enumerable.Range(0, 32)), "Wrong first group");
        fires.RemoveRange(0, 32);
        Require(Survey(2).SequenceEqual(Enumerable.Range(32, 32)), "Skipped after burnout");
        Require(Survey(3).SequenceEqual(new[] { 64, 65 }), "Lost the last tie");
        Require(Survey(4).First() == 32, "Missed a new sweep");
        fires.RemoveRange(32, 2);
        Require(Survey(5).First() == 32, "Waited on an empty fire front");
        fires.Add((66, Vector3.right));
        Survey(6);
        Require(Survey(7, 2).First() == 32, "Reused an old departure");
    }

    private static void CheckBurningTiles(VisualElement root, ILoc loc)
    {
        var board = new ResponseBoard();
        var grid = ResponseBoard.Grid;
        ushort flame = PackedCell.Pack(5, 9, 2, 0, 0, 4);
        board.Cells[grid.ToIndex(3, 4, 1)] = flame;
        board.Cells[grid.ToIndex(3, 4, 2)] = flame;
        board.Cells[grid.ToIndex(6, 4, 1)] = flame;
        board.Cells[grid.ToIndex(4, 4, 1)] = PackedCell.Pack(0, 9, 2, 0, 0, 3);
        var targets = new WardenTargetSelector(board.Field(new NativeResourceCoordinator()));
        Vector3? access = new Vector3(4.5f, 1, 4.5f);
        var moves = new List<Vector3>();
        var view = new ResponseFireLocator(loc, targets, () => access, 2, moves.Add);
        root.Add(view.Button);
        view.Refresh();
        Require(view.Button.text == "Show fire · 2 tiles burning", "Miscounted stacked flames or a fuel-free flash");
        void Click()
        {
            using var submit = EventBase<NavigationSubmitEvent>.GetPooled();
            submit.target = view.Button;
            view.Button.SendEvent(submit);
        }
        Click();
        Require(moves.Single() == new Vector3(3.5f, 1, 4.5f), "Missed nearest flame");
        access = new Vector3(6.5f, 1, 4.5f);
        Click();
        Require(view.Button.text == "Show fire · 1 tile burning" && moves.Last() == access, "Held the old entrance");
        access = new Vector3(6.5f, 4, 4.5f);
        Click();
        Require(view.Button.style.display == DisplayStyle.None && moves.Count == 2, "Ignored vertical range");
        access = null;
        view.Refresh();
        Require(view.Button.style.display == DisplayStyle.None, "Kept a missing entrance");
        view.Button.RemoveFromHierarchy();
    }

    private static (CameraService, ILevelVisibilityService, WildfireCamera) CreateCamera(VisualElement root)
    {
        var map = new MapSize(null, null);
        Set(map, "<TerrainSize>k__BackingField", new Vector3Int(9, 9, 5));
        var camera = Empty<CameraService>();
        Set(camera, "_mapSize", map);
        var spec = typeof(CameraService).Assembly.GetType("Timberborn.CameraSystem.CameraServiceSpec", true);
        Set(camera, "_cameraServiceSpec", Activator.CreateInstance(spec, true));
        var levels = AlertBench.Levels(map, 1);
        var layout = Empty<UILayout>();
        var container = new VisualElement();
        root.Add(container);
        Set(layout, "_absoluteItems", container);
        return (camera, levels, new WildfireCamera(camera, levels, layout));
    }

    // Bind the actual fragment and CameraService with a supplied station
    // report. A selected station can change messages without being reselected.
    private static void CheckBell(VisualElement root, ILoc loc, FireSafetyField field, BlockedApproach report)
    {
        var (camera, levels, view) = CreateCamera(root);
        var targets = new WardenTargetSelector(field);
        var crew = new FireBellMobilization(new FireBellRoster(), field, targets, null, null,
            new NativeResourceCoordinator());
        var host = new GameObject("Bell panel");
        var keeper = new GameObject("Bell keeper");
        var fragment = new FireBellPreparationFragment(loc, crew, field, view, targets, null, new BrigadeMarkers(view),
            new ResourceMarker(null, view), Tips(loc));
        var panel = fragment.InitializeFragment();
        root.Add(panel);
        try
        {
            var station = new FireBellStation(crew) { Standby = BellStandby.NoApproach, Obstruction = report };
            var workplace = Empty<Workplace>();
            var status = Empty<OwnedStructureFireStatus>();
            Set(status, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
            var gate = Empty<Enterable>();
            var district = Empty<DistrictBuilding>();
            var center = Empty<DistrictCenter>();
            var stores = Empty<DistrictInventoryRegistry>();
            var type = typeof(Inventory).Assembly.GetType("Timberborn.InventorySystem.InventoryRegistry", true);
            Set(stores, "_publicInventoryRegistry", Activator.CreateInstance(type, new List<string> { "Water" }.AsReadOnlyList()));
            station.Returns = Empty<Inventory>();
            var entrance = new BuildingAccessible();
            var keeperEntry = new KeeperEntry(field);
            BindWithLookups(host, new[] { typeof(FireBrigadeWorkplace) }, station, workplace, entrance, keeperEntry,
                new global::Timberborn.BlockingSystem.BlockableObject(), Empty<PausableBuilding>(),
                status, gate, district, center, stores, station.Returns, new Inventories(), Empty<global::Timberborn.EntitySystem.EntityComponent>());
            ConfigureStorage(station.Returns, Goods("Water"), "Water", "Wildfire.BucketReturns", FireBellStation.BrigadeLimit);
            Set(district, "<District>k__BackingField", center);
            var worker = Empty<Worker>();
            var entry = Empty<Enterer>();
            var shift = Empty<WorkerWorkingHours>();
            BindWithLookups(keeper, new[] { typeof(global::Timberborn.Carrying.GoodCarrier),
                typeof(BorrowedDutyExecutor), typeof(WardenExecutor) }, worker, entry, shift);
            Set(shift, "_ignoreWorkingHours", true);
            Set(worker, "<Workplace>k__BackingField", workplace);
            worker.EnableComponent();
            var staff = new List<Worker>();
            Set(workplace, "_assignedWorkers", staff);
            Set(workplace, "_workplaceSpec", new WorkplaceSpec { MaxWorkers = 1 });
            var access = Empty<Accessible>();
            Set(access, "_accesses", new List<Vector3> { new(.5f, 1, 4.5f) });
            Set(entrance, "<Accessible>k__BackingField", access);
            station.Awake();
            keeperEntry.Awake();
            Set(station, "<Finished>k__BackingField", true);
            workplace.EnableComponent();
            fragment.ShowFragment(station);
            void Expect(string text)
            {
                fragment.UpdateFragment();
                Require(panel.Query<Label>().ToList().Any(l => l.text.Contains(text)), "Missing bell state: " + text);
            }
            Expect("Vacant");
            Expect("Returns 0/3");
            Expect("Workplaces 0/0 · Returns 0/3");
            var summary = panel.Q<Label>("WildfireFireBellStatus");
            Require(summary.text == "Vacant\nWorkplaces 0/0 · Returns 0/3" &&
                summary.pickingMode == PickingMode.Position, "Bell summary or detail hover unavailable");
            VolunteerBench.DuringReturn(station, center, () =>
            {
                Expect("Vacant\nHeading back");
                staff.Add(worker);
                Expect("On the way\nHeading back");
                Set(district, "<District>k__BackingField", null);
                Expect("Path missing\nHeading back");
                Set(district, "<District>k__BackingField", center);
                BucketWalkBench.EndKeeperShift(shift);
                Expect("Shift ended\nHeading back");
                Set(shift, "_ignoreWorkingHours", true);
                ClosureBench.SetWarning(status, false, true);
                Expect("Unsafe heat\nHeading back");
                ClosureBench.SetWarning(status, true, false);
                Expect("Fire damage\nHeading back");
                Require(panel.Q<Button>("WildfireShowVolunteer").style.display == DisplayStyle.Flex,
                    "Closing the bell lost the returning volunteer");
                staff.Clear();
                ClosureBench.SetWarning(status, false, false);
            });
            Expect("Vacant\nWorkplaces");
            VolunteerBench.DuringReturn(station, center, () =>
            {
                Expect("Vacant\nReturning with water\nToxic smoke blocked a throw");
                var hazard = panel.Q<Button>("WildfireBlockedApproach");
                Require(hazard.style.display == DisplayStyle.Flex && hazard.text == "Tainted 2",
                    "Lost the obstruction during a loaded return");
                ClosureBench.SetWarning(status, false, true);
                Expect("Unsafe heat\nReturning with water");
                Require(hazard.style.display == DisplayStyle.None, "Closed bell still offered a route");
                ClosureBench.SetWarning(status, false, false);
            }, new BlockedThrow(report, RouteHazard.TaintedSmoke));
            Expect("Vacant\nWorkplaces");
            Require(panel.Q<Button>("WildfireShowVolunteer").style.display == DisplayStyle.None,
                "The bell kept a departed volunteer");
            Debug.Log("BENCH bell kept the returning volunteer visible through keeper and closure changes");
            station.Returns.GiveExisting(WardenEquipment.Bucket);
            Expect("Returns 1/3");
            staff.Add(worker);
            Expect("On the way");
            var duty = new BrigadeDutyFragment(loc, new BrigadeMarkers(view), NativeBench.Tips(loc));
            var selected = duty.InitializeFragment();
            root.Add(selected);
            duty.ShowFragment(worker);
            void ExpectKeeper(string text)
            {
                duty.UpdateFragment();
                var actual = selected.Q<Label>("WildfireBrigadeDuty").text;
                Require(actual == text, $"Expected {text}, saw {actual}");
            }
            ExpectKeeper("Keeper away");
            Set(district, "<District>k__BackingField", null);
            ExpectKeeper("Keeper disconnected");
            Set(district, "<District>k__BackingField", center);
            workplace.DisableComponent();
            ExpectKeeper("Keeper paused");
            workplace.EnableComponent();
            ClosureBench.SetWarning(status, true, true);
            Expect("Unsafe heat");
            ExpectKeeper("Keeper heat");
            ClosureBench.SetWarning(status, true, false);
            Expect("Fire damage");
            ExpectKeeper("Keeper damage");
            staff.Clear();
            ClosureBench.SetWarning(status, false, false);
            Expect("Vacant");
            staff.Add(worker);
            Set(entry, "<CurrentBuilding>k__BackingField", gate);
            Expect("Need safe path");
            ExpectKeeper("Keeper at post");
            BucketWalkBench.EndKeeperShift(shift);
            ExpectKeeper("Keeper off duty");
            Set(shift, "_ignoreWorkingHours", true);
            ExpectKeeper("Keeper at post");
            duty.ClearFragment();
            selected.RemoveFromHierarchy();
            Require(panel.Q<Button>("WildfireShowVolunteer").style.display == DisplayStyle.None,
                "A staffed bell with no active crew offered a volunteer");
            var fire = panel.Q<Button>("WildfireShowFire");
            Require(fire.style.display == DisplayStyle.Flex && fire.text == "Show fire · 1 tile burning", "No local fire at bell");
            using var focus = EventBase<NavigationSubmitEvent>.GetPooled();
            focus.target = fire;
            Require(levels.MaxVisibleLevel == 1, "Bell refresh changed the cutaway");
            fire.SendEvent(focus);
            Require(levels.MaxVisibleLevel == 3, "Bell left the burning tile hidden");
            Require(camera.Target == new Vector3(8.5f, 3, 4.5f), $"Wrong flame target {camera.Target}");
            var tank = panel.Q<Toggle>("Wildfire.FireBell.AllowTank");
            var caption = tank.Q<Label>();
            Require(panel.ClassListContains("entity-sub-panel") && panel.ClassListContains("bg-sub-box--green") &&
                summary.ClassListContains("entity-panel__text") && panel.Q<Label>("WildfireTankHelp").ClassListContains("entity-panel__text"),
                "Bell should share the workplace background and text styles");
            Require(tank.ClassListContains("game-toggle") && tank.ClassListContains("entity-panel__toggle") &&
                caption?.text == tank.text && caption.style.color.keyword == StyleKeyword.Null &&
                caption.style.whiteSpace == WhiteSpace.Normal, "Backup toggle overrides the hauling toggle skin");
            Require(fire.ClassListContains("entity-fragment__button--green"), "Missing native fire action style");
            Require(!tank.value && !station.AllowTankWater, "Tank access should start disabled");
            var help = panel.Q<Label>("WildfireTankHelp");
            Require(help.style.display == DisplayStyle.None, "Disabled backup showed a report");
            tank.value = true;
            Require(station.AllowTankWater && help.text == "No spare water", "Empty district did not explain the reserve");
            ClosureBench.SetWarning(status, false, true);
            fragment.UpdateFragment();
            Require(help.style.display == DisplayStyle.None, "Closed bell kept an active backup report");
            ClosureBench.SetWarning(status, false, false);
            fragment.ClearFragment();
            Require(fire.style.display == DisplayStyle.None, "Held a stale fire on deselection");
            fragment.ShowFragment(station);
            Require(tank.value && help.text == "No spare water", "Reselection lost the current supply");
            CheckTankClosure(panel, station, fragment, camera);
            tank.value = false;
            Require(!station.AllowTankWater && help.style.display == DisplayStyle.None, "Revoked backup still showed a supply");
            var show = panel.Q<Button>("WildfireBlockedApproach");
            Require(show.style.display == DisplayStyle.Flex && show.text == "Tainted 2", "Bell did not offer a location");
            using var click = EventBase<NavigationSubmitEvent>.GetPooled();
            click.target = show;
            show.SendEvent(click);
            Require(levels.MaxVisibleLevel == 3, "A lower route hid the fire");
            Require(camera.Target == new Vector3(3.5f, 2, 4.5f), $"Wrong camera target {camera.Target}");
            station.Obstruction = null;
            fragment.UpdateFragment();
            Require(show.style.display == DisplayStyle.None && root.Q("WildfireBlockedTile") == null,
                "Unchanged status held a stale location");
            station.Obstruction = report;
            station.Standby = BellStandby.NoShore;
            fragment.UpdateFragment();
            Require(show.style.display == DisplayStyle.None, "Blamed smoke for missing water");
            Debug.Log($"BENCH Bell route camera {camera.Target}, stale and unrelated hints hidden");
        }
        finally
        {
            panel.RemoveFromHierarchy();
            UnityEngine.Object.DestroyImmediate(keeper);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static void CheckTankClosure(VisualElement panel, FireBellStation station,
        FireBellPreparationFragment fragment, CameraService camera)
    {
        var host = new GameObject("Water 26/30");
        var other = new GameObject("Spare tank");
        var district = station.GetComponent<DistrictBuilding>().District;
        var stores = district.GetComponent<DistrictInventoryRegistry>();
        var target = new Vector3(2.5f, 1, 2.5f);
        host.transform.position = target;
        var tank = BucketWalkBench.WaterTank(host, district, target);
        var reserve = BucketWalkBench.WaterTank(other, district, Vector3.one);
        var status = tank.GetComponent<OwnedStructureFireStatus>();
        var block = new ConstructionFireBlock(tank.GetComponent<global::Timberborn.BlockingSystem.BlockableObject>());
        tank.GiveExisting(new global::Timberborn.Goods.GoodAmount("Water", 26));
        stores.Add(tank);
        stores.Add(reserve);
        var button = panel.Q<Button>("WildfireShowClosedTank");
        var help = panel.Q<Label>("WildfireTankHelp");
        var policy = panel.Q<Toggle>("Wildfire.FireBell.AllowTank");
        void Click()
        {
            using var click = EventBase<NavigationSubmitEvent>.GetPooled();
            click.target = button;
            button.SendEvent(click);
        }
        try
        {
            block.SetBlocked(true);
            ClosureBench.SetWarning(status, true, true);
            fragment.ShowFragment(station);
            Require(button != null && button.style.display == DisplayStyle.Flex && button.text == "Closed 26/30" && help.text == "Hot tank",
                $"Heat-closed 26/30 tank not explained. Supply text {help.text}");
            Click();
            Require(camera.Target == target, "Missed closed tank");
            var bell = station.GetComponent<OwnedStructureFireStatus>();
            ClosureBench.SetWarning(bell, false, true);
            fragment.ShowFragment(station);
            Require(button.style.display == DisplayStyle.Flex && panel.Query<Label>().ToList().Any(l => l.text.Contains("Unsafe heat")),
                "Closing both buildings hid the tank or bell warning");
            ClosureBench.SetWarning(bell, false, false);
            ClosureBench.SetWarning(status, true, false);
            fragment.ShowFragment(station);
            Require(help.text == "Damaged tank" && button.text == "Closed 26/30", "Tank still blamed heat after cooling");
            tank.ReserveStock(new global::Timberborn.Goods.GoodAmount("Water", 11));
            fragment.ShowFragment(station);
            Require(button.style.display == DisplayStyle.None && help.text == "No spare water",
                "Blamed damage despite insufficient unreserved water");
            tank.UnreserveStock(new global::Timberborn.Goods.GoodAmount("Water", 11));
            fragment.ShowFragment(station);
            policy.value = false;
            Require(button.style.display == DisplayStyle.None, "Revoking backup kept a tank suggestion");
            policy.value = true;
            Require(button.style.display == DisplayStyle.Flex, "Missing tank after restoring backup");
            camera.MoveTargetTo(Vector3.one);
            var before = camera.Target;
            reserve.GiveExisting(new global::Timberborn.Goods.GoodAmount("Water", 16));
            Click();
            Require(camera.Target == before && button.style.display == DisplayStyle.None && help.text.Contains("Spare tanks 1"),
                "Stale click led to a closed tank with other water available");
            reserve.ReserveStock(WardenEquipment.Bucket);
            fragment.ShowFragment(station);
            Require(button.style.display == DisplayStyle.Flex, "Reserved water hid the closure");
            ClosureBench.SetWarning(status, false, false);
            fragment.ShowFragment(station);
            Require(button.style.display == DisplayStyle.None, "Blamed fire for an unrelated block");
            block.SetBlocked(false);
            fragment.ShowFragment(station);
            Require(help.text.Contains("Spare tanks 1") && tank.AmountInStock("Water") == 26,
                "Reopened tank did not restore backup or inspection moved water");
            reserve.UnreserveStock(WardenEquipment.Bucket);
            Debug.Log("BENCH 26/30 tank and bell heat closures, damage, camera, other supply and reopening");
        }
        finally
        {
            stores.Remove(tank);
            stores.Remove(reserve);
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(other);
            fragment.ShowFragment(station);
        }
    }
}
