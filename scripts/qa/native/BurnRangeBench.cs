using Timberborn.BlockSystem;
using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.Common;
using Timberborn.CharacterNavigation;
using Timberborn.Goods;
using Timberborn.EntitySystem;
using Timberborn.Emptying;
using Timberborn.EnterableSystem;
using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.Navigation;
using Timberborn.WorkSystem;
using Timberborn.StatusSystem;
using Wildfire.Timberborn.FireSafety;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class BurnRangeBench
{
    internal static void Run()
    {
        BrigadeSettingsBench.Run();
        var donorHost = new GameObject("Workplace");
        var bellHost = new GameObject("Bell");
        var stationHost = new GameObject("Warden");
        var runnerHost = new GameObject("Volunteer");
        var keeperHost = new GameObject("Keeper");
        var wardenHost = new GameObject("Warden employee");
        try
        {
            var coverage = new FireResponseCoverage();
            var roster = new FireBellRoster();
            var bell = new FireBellStation(new FireBellMobilization(roster, null, null, null, null, null));
            var district = Empty<DistrictCenter>();
            var local = Empty<DistrictBuilding>();
            Set(local, "<District>k__BackingField", district);
            var bellRange = new FireBellRange(null, null, coverage);
            var status = Empty<OwnedStructureFireStatus>();
            Set(status, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
            var bellPause = Empty<PausableBuilding>();
            var bellJobs = Empty<Workplace>();
            var bellAccess = Empty<Accessible>();
            var bellEntity = Empty<EntityComponent>();
            var bellId = Guid.NewGuid();
            Set(bellEntity, "<EntityId>k__BackingField", bellId);
            var gate = Empty<Enterable>();
            var keepers = new List<Worker>();
            Set(bellJobs, "_assignedWorkers", keepers);
            bell.Returns = Empty<Inventory>();
            var validator = Empty<Emptiable>();
            BindWithLookups(bellHost, new[] { typeof(IInventoryValidator) }, local, gate, bell, bellRange,
                status, bellPause, bellJobs, bellEntity, Empty<BlockObject>(), Empty<BuildingAccessible>(), new global::Timberborn.TemplateSystem.TemplateSpec { TemplateName = "Wildfire.FireBell.Folktails" }, validator,
                bell.Returns, new Inventories(), new BlockableObject());
            validator.EnableComponent();
            ConfigureStorage(bell.Returns, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"),
                "Wildfire.BucketReturns", FireBellStation.BrigadeLimit);
            Set(bell.Returns, "<PublicOutput>k__BackingField", true);
            Set(bellAccess, "_accesses", new List<Vector3> { new(0.5f, 2, 4.5f) });
            Set(bell, "<Access>k__BackingField", bellAccess);
            Set(bell, "<Workplace>k__BackingField", bellJobs);
            Set(bell, "<Finished>k__BackingField", true);
            bellJobs.EnableComponent();
            bellRange.Awake();

            var station = new WardenStation(null);
            var stationRange = new WardenStationRange(null, null, coverage);
            var supply = Empty<Inventory>();
            var jobs = Empty<Workplace>();
            var wardens = new List<Worker>();
            Set(jobs, "_assignedWorkers", wardens);
            var entry = Empty<Accessible>();
            var accesses = new List<Vector3> { new(36.5f, 2, 4.5f) };
            Set(entry, "_accesses", accesses);
            var stationDistrict = Empty<DistrictBuilding>();
            Set(stationDistrict, "<District>k__BackingField", district);
            var stationBlock = new BlockableObject();
            var stationFire = Empty<OwnedStructureFireStatus>();
            Set(stationFire, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            Set(stationFire, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
            var stationGate = Empty<Enterable>();
            Bind(stationHost, stationGate, stationBlock, stationFire, station, stationRange, stationDistrict, Empty<PausableBuilding>(), jobs, Empty<EntityComponent>(),
                supply, new Inventories(), Empty<BlockObject>(), Empty<BuildingAccessible>());
            Set(station, "<Access>k__BackingField", entry);
            Set(station, "<Workplace>k__BackingField", jobs);
            ConfigureStorage(supply, Goods("Water"), "Water", "Station");
            station.InitializeInventory(supply);
            jobs.EnableComponent();
            Set(station, "_finished", true);
            stationRange.Awake();

            var grid = new FireGrid(40, 12, 5);
            // Exact shared edge at x=16. One level above it is outside both spheres.
            BurnSite Site(int x, int z = 2) => new(Guid.NewGuid(), grid.ToIndex(x, 4, z));
            var sites = new[] { Site(15), Site(16), Site(16, 3), Site(17) };
            var plan = new PlannedBurn(sites, 0, 0, 0, 0, 0, 0, default, false);
            var covered = plan with { OutsideResponseRange = 1 };
            bool bank = true;
            int surveys = 0;
            PlannedBurn Review() => coverage.Review(grid, plan, (_, _) => { surveys++; return bank; });
            int Outside() => Review().OutsideResponseRange;
            string Alert(int site) => coverage.AlertKey(grid, sites[site].Cell);
            Require(Outside() == 4 && Alert(1) == "Wildfire.FireAlert.Outside", "Unfinished ranges counted");
            bellRange.OnEnterFinishedState();
            Require(Outside() == 2, "Bell edge mismatch");
            stationRange.OnEnterFinishedState();
            Require(Outside() == 1, "Overlapping ranges double counted or ignored elevation");
            Require(Review() == covered with { InRangeWithoutStaff = 3 }, "Empty stations looked staffed");
            Require(Alert(1) == "Wildfire.FireAlert.NoKeeper" && Alert(2) == "Wildfire.FireAlert.Outside",
                "Fire warning missed vertical range or staffing");
            Require(coverage.AlertKey(grid, sites[1].Cell, true) == "Wildfire.BuildingFire.NoKeeper" &&
                coverage.AlertKey(grid, sites[2].Cell, true) == "Wildfire.BuildingFire.Outside",
                "Building fire warning lost vertical range or staffing");
            Set(local, "<District>k__BackingField", (DistrictCenter)null);
            Require(Review() == covered with { InRangeWithoutStaff = 2, SitesWithoutDistrict = 1 } &&
                Alert(0) == "Wildfire.FireAlert.Disconnected" && Alert(1) == "Wildfire.FireAlert.Unstaffed",
                "A disconnected bell hid a connected station or a broken path");
            Set(stationDistrict, "<District>k__BackingField", (DistrictCenter)null);
            Require(Review() == covered with { SitesWithoutDistrict = 3 } &&
                coverage.AlertKey(grid, sites[3].Cell, true) == "Wildfire.BuildingFire.Disconnected",
                "A disconnected station looked staffed");
            Set(local, "<District>k__BackingField", district);
            Set(stationDistrict, "<District>k__BackingField", district);
            var pack = Empty<Inventory>();
            wardens.Add(Assign(wardenHost, jobs, null, pack));
            Require(Review() == covered with { InRangeWithoutStaff = 1, SitesWithoutWardenWater = 2 } && Alert(1) == "Wildfire.FireAlert.NoWater",
                "An empty station looked supplied or lost its on-duty worker");
            supply.GiveExisting(WardenEquipment.Bucket);
            var entryWarden = wardens[0].GetComponent<Enterer>();
            Require(Review() == covered with { InRangeWithoutStaff = 1, SitesWithWardenAway = 2 } &&
                FireResponseCoverage.OnWatch(station) && Alert(1) == "Wildfire.FireAlert.Warden",
                "The burn review should warn about travel without taking the Warden off duty");
            Set(entryWarden, "<CurrentBuilding>k__BackingField", stationGate);
            Require(Review() == covered with { InRangeWithoutStaff = 1 }, "On-shift Warden missed shared edge");
            Require(Alert(1) == "Wildfire.FireAlert.Warden" && Alert(0) == "Wildfire.FireAlert.NoKeeper",
                "An unstaffed bell hid the overlapping Warden");
            var wardenHours = wardens[0].GetComponent<WorkerWorkingHours>();
            BucketWalkBench.EndKeeperShift(wardenHours);
            Require(Review() == covered with { InRangeWithoutStaff = 1, SitesOffDuty = 2 } &&
                Alert(1) == "Wildfire.FireAlert.WardenOffDuty" &&
                coverage.AlertKey(grid, sites[3].Cell, true) == "Wildfire.BuildingFire.WardenOffDuty",
                "A stocked station after hours looked vacant or ready");
            Set(wardenHours, "_ignoreWorkingHours", true);
            supply.TakeExisting(WardenEquipment.Bucket);
            Set(entryWarden, "<CurrentBuilding>k__BackingField", null);
            pack.GiveExisting(WardenEquipment.Bucket);
            Require(Review() == covered with { InRangeWithoutStaff = 1 } && Alert(3) == "Wildfire.FireAlert.Warden",
                "A loaded Warden needed a second water at the station");
            pack.TakeExisting(WardenEquipment.Bucket);
            Set(entryWarden, "<CurrentBuilding>k__BackingField", stationGate);
            keepers.Add(Assign(keeperHost, bellJobs, gate));
            var entryKeeper = keepers[0].GetComponent<Enterer>();
            Set(entryKeeper, "<CurrentBuilding>k__BackingField", null);
            Require(Alert(0) == "Wildfire.FireAlert.AwaitingKeeper" && Review().SitesAwaitingKeeper == 1 &&
                coverage.AlertKey(grid, sites[0].Cell, true) == "Wildfire.BuildingFire.AwaitingKeeper",
                "An assigned keeper away from the bell looked vacant or ready");
            Set(entryKeeper, "<CurrentBuilding>k__BackingField", gate);
            var keeperHours = keepers[0].GetComponent<WorkerWorkingHours>();
            BucketWalkBench.EndKeeperShift(keeperHours);
            Require(Review() == covered with { SitesOffDuty = 1, SitesWithoutWardenWater = 2 },
                "A keeper still inside the bell after hours looked ready or hid a staffed station");
            Set(keeperHours, "_ignoreWorkingHours", true);
            var donor = new FireBrigadeWorkplace(roster);
            var donorJobs = Empty<Workplace>();
            var crew = new List<Worker>();
            Set(donorJobs, "_assignedWorkers", crew);
            Set(donor, "<Workplace>k__BackingField", donorJobs);
            var donorPause = Empty<PausableBuilding>();
            var donorEntity = Empty<EntityComponent>();
            var donorId = Guid.NewGuid();
            Set(donorEntity, "<EntityId>k__BackingField", donorId);
            var membership = Empty<DistrictBuilding>();
            var stores = Empty<DistrictInventoryRegistry>();
            var depot = Empty<Inventory>();
            var input = Empty<Emptiable>();
            BindWithLookups(donorHost, new[] { typeof(IInventoryValidator) }, donor, membership, district, stores,
                depot, new Inventories(), donorEntity, new BlockableObject(), input, donorJobs, donorPause);
            donorJobs.EnableComponent();
            input.EnableComponent();
            var type = typeof(Inventory).Assembly.GetType("Timberborn.InventorySystem.InventoryRegistry", true);
            Set(stores, "_publicInventoryRegistry", Activator.CreateInstance(type, new List<string> { "Water" }.AsReadOnlyList()));
            roster.Workplaces.Register(donorId, donor);
            Set(donor, "<Supported>k__BackingField", true);
            Set(membership, "<District>k__BackingField", district);
            Require(Review() == covered with { SitesWithoutWardenWater = 2, SitesWithoutBrigade = 1 } && Alert(0) == "Wildfire.FireBell.NoParticipation",
                "A protected workplace looked like a volunteer");
            bell.BeginSurvey();
            donor.SetVolunteers(true);
            Require(bell.Staffing.Participants == 1, "A quiet bell counted participants before the panel asked");
            Set(membership, "<District>k__BackingField", Empty<DistrictCenter>());
            Require(bell.Staffing.Participants == 1, "The same survey repeated the district count");
            Require(Alert(0) == "Wildfire.FireBell.NoParticipation", "A neighboring district supplied the brigade");
            bell.BeginSurvey();
            Require(bell.Staffing.Participants == 0, "The next bell survey retained an old district");
            Set(membership, "<District>k__BackingField", district);
            stores.Add(bell.Returns);
            var shortHanded = covered with { SitesWithoutWardenWater = 2, SitesWithoutBrigadeStaff = 1 };
            Require(Review() == shortHanded && Alert(0) == "Wildfire.FireBell.NoCrew" &&
                coverage.AlertKey(grid, sites[0].Cell, true) == "Wildfire.BuildingFire.NoCrew",
                "Consent at an empty workplace counted as a brigade");
            crew.Add(Volunteer(runnerHost, donorJobs, roster));
            bell.BeginSurvey();
            Require(bell.Staffing == new BrigadeStaffing(1, 1), "Missing staffed donor");
            Set(donorPause, "<Paused>k__BackingField", true);
            Require(Review() == shortHanded && Alert(0) == "Wildfire.FireBell.NoCrew",
                "A paused donor counted between bell surveys");
            Set(donorPause, "<Paused>k__BackingField", false);
            var donorBurn = plan with { Sites = new[] { new BurnSite(donorId, sites[0].Cell) } };
            Require(coverage.Review(grid, donorBurn, (_, _) => throw new InvalidOperationException("Surveyed an unstaffed bell")) == donorBurn with { SitesWithoutBrigadeStaff = 1 },
                "An ignition target supplied its own volunteers");
            CheckSecondWorkplace(bell, district, plan => coverage.Review(grid, plan, (_, _) => true), donorBurn);
            Require(Review() == covered with { SitesWithoutWardenWater = 1 } &&
                Alert(0) == "Wildfire.FireAlert.Keeper" &&
                !stores.ActiveInventoriesWithCapacity("Water").Contains(bell.Returns),
                "Shore crew required a tank or haulers could supply the bell");
            Set(validator, "<IsMarkedForEmptying>k__BackingField", true);
            Require(Alert(0) == "Wildfire.FireAlert.NoBucketStorage", "Bell accepted returns while emptying");
            Set(validator, "<IsMarkedForEmptying>k__BackingField", false);
            bell.Returns.GiveExisting(new GoodAmount("Water", FireBellStation.BrigadeLimit));
            bell.AllowTankWater = true;
            Require(stores.ActiveInventoriesWithStock("Water").Contains(bell.Returns) &&
                !BrigadeStorage.HasSpareWater(bell.Returns, 0), "Bell became a backup tank");
            bell.AllowTankWater = false;
            Require(Review() == covered with { SitesWithoutBucketStorage = 1, SitesWithoutWardenWater = 2 } &&
                Alert(0) == "Wildfire.FireAlert.NoBucketStorage" &&
                coverage.AlertKey(grid, sites[0].Cell, true) == "Wildfire.BuildingFire.NoBucketStorage",
                "Missing storage looked like a ready brigade");
            supply.GiveExisting(WardenEquipment.Bucket);
            Require(Review() == covered with { SitesWithoutBucketStorage = 1 } && Alert(1) == "Wildfire.FireAlert.Warden",
                "Missing storage hid a supplied overlapping Warden");
            supply.TakeExisting(WardenEquipment.Bucket);
            ConfigureStorage(depot, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"), "Depot", 30);
            Set(depot, "<PublicInput>k__BackingField", true);
            Set(depot, "<PublicOutput>k__BackingField", true);
            stores.Add(depot);
            Require(Review() == covered with { SitesWithoutWardenWater = 1 } && Alert(1) == "Wildfire.FireAlert.Keeper",
                "A dry Warden hid the staffed bell");
            supply.GiveExisting(WardenEquipment.Bucket);
            Set(entryWarden, "<CurrentBuilding>k__BackingField", gate);
            Require(Review() == covered with { SitesWithWardenAway = 1 },
                "A ready bell covers the shared point, and its entrance is not the Warden station");
            Set(entryWarden, "<CurrentBuilding>k__BackingField", stationGate);
            Require(Review() == covered, "Keeper at the bell overlooked");
            bank = false;
            surveys = 0;
            Require(Review() == covered with { SitesWithoutNearbyPickup = 1 } && surveys == 1,
                "The shared edge has Warden water but the bell alone has no pickup");
            Require(Alert(0) == "Wildfire.FireAlert.Keeper" && surveys == 1, "Survey ran during a live alert");
            bank = true;
            Require(Alert(0) == "Wildfire.FireAlert.Keeper", "Fire warning missed the keeper");
            var stationPause = station.GetComponent<PausableBuilding>();
            Set(stationPause, "<Paused>k__BackingField", true);
            Require(Outside() == 2 && Alert(3) == "Wildfire.FireAlert.StationClosed" &&
                coverage.AlertKey(grid, sites[3].Cell, true) == "Wildfire.BuildingFire.StationClosed" &&
                Alert(1) == "Wildfire.FireAlert.Keeper", "Paused station counted or hid an available keeper");
            Set(stationPause, "<Paused>k__BackingField", false);
            var closure = new ConstructionFireBlock(stationBlock);
            closure.SetBlocked(true);
            ClosureBench.SetWarning(stationFire, false, true);
            Require(jobs.Enabled && !station.Operational && Outside() == 2 &&
                Alert(3) == "Wildfire.FireAlert.StationHot" && Alert(1) == "Wildfire.FireAlert.Keeper" &&
                coverage.AlertKey(grid, sites[3].Cell, true) == "Wildfire.BuildingFire.StationHot",
                "A blocked station with an enabled workplace offered protection or hid the keeper");
            ClosureBench.SetWarning(stationFire, true, false);
            Require(Alert(3) == "Wildfire.FireAlert.StationDamaged", "Station damage mistaken for a staffing issue");
            closure.SetBlocked(false);
            ClosureBench.SetWarning(stationFire, false, false);
            Require(station.Operational && Review() == covered, "Reopened station lost coverage");
            keepers.Clear();
            Set(bellPause, "<Paused>k__BackingField", true);
            Require(Outside() == 2 && Alert(0) == "Wildfire.FireAlert.BellClosed", "Paused bell counted");
            Set(bellPause, "<Paused>k__BackingField", false);
            var bellClosure = new ConstructionFireBlock(bell.GetComponent<BlockableObject>());
            bellClosure.SetBlocked(true);
            ClosureBench.SetWarning(status, true, true);
            Require(Outside() == 2 && Alert(0) == "Wildfire.FireAlert.BellHot" &&
                coverage.AlertKey(grid, sites[0].Cell, true) == "Wildfire.BuildingFire.BellHot" &&
                Alert(1) != "Wildfire.FireAlert.BellHot", "A hot bell missed its closure or hid an open Warden");
            ClosureBench.SetWarning(status, true, false);
            Require(Alert(0) == "Wildfire.FireAlert.BellDamaged", "A cooled bell missed its repair");
            ClosureBench.SetWarning(status, false, false);
            bellClosure.SetBlocked(false);
            Set(bellPause, "<Paused>k__BackingField", true);
            accesses.Clear();
            Require(Outside() == 4, "Stale Warden access");
            accesses.Add(new Vector3(36.5f, 2, 4.5f));
            Set(bellPause, "<Paused>k__BackingField", false);
            Require(Outside() == 1, "Restored stations ignored");
            stationRange.OnExitFinishedState();
            Require(Outside() == 2, "Retired station counted");
            var targeted = plan with { Sites = new[] { new BurnSite(bellId, grid.ToIndex(0, 4, 2)) } };
            Require(coverage.Review(grid, targeted, (_, _) => throw new InvalidOperationException("Surveyed a targeted bell")) == targeted with { OutsideResponseRange = 1 },
                "A targeted bell protected its own burn");
            coverage.Unload();
            Require(Outside() == 4, "Retained ranges after unload");
            Debug.Log("BENCH burn review shared edge, staffing, height, pause, exit, target and access changes");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(runnerHost);
            UnityEngine.Object.DestroyImmediate(donorHost);
            UnityEngine.Object.DestroyImmediate(keeperHost);
            UnityEngine.Object.DestroyImmediate(wardenHost);
            UnityEngine.Object.DestroyImmediate(bellHost);
            UnityEngine.Object.DestroyImmediate(stationHost);
        }
    }

    // The first workplace is itself a burn target. Only the second one
    // can cover it, even if the panel still shows both crews on shift.
    private static void CheckSecondWorkplace(FireBellStation bell, DistrictCenter district,
        Func<PlannedBurn, PlannedBurn> review, PlannedBurn target)
    {
        var roster = bell.Mobilization.Roster;
        var id = Guid.NewGuid();
        var donor = new FireBrigadeWorkplace(roster);
        var host = new GameObject("Second workplace");
        var workerHost = new GameObject("Second volunteer");
        try
        {
            var jobs = Empty<Workplace>();
            var membership = Empty<DistrictBuilding>();
            var entity = Empty<EntityComponent>();
            Set(entity, "<EntityId>k__BackingField", id);
            Set(membership, "<District>k__BackingField", district);
            Bind(host, donor, membership, entity, jobs, Empty<PausableBuilding>());
            var worker = Volunteer(workerHost, jobs, roster);
            Set(jobs, "_assignedWorkers", new List<Worker> { worker });
            jobs.EnableComponent();
            Set(donor, "<Workplace>k__BackingField", jobs);
            Set(donor, "<Supported>k__BackingField", true);
            donor.SetVolunteers(true);
            roster.Workplaces.Register(id, donor);

            bell.BeginSurvey();
            Require(FireResponseCoverage.OnWatch(bell) && bell.Staffing == new BrigadeStaffing(2, 2),
                "Coverage lost a workplace from the full count");
            workerHost.transform.position = new Vector3(16.5f, 2, 4.5f);
            Require(review(target) == target, "A volunteer at the range limit missed the call");
            workerHost.transform.position = new Vector3(17.5f, 2, 4.5f);
            Require(review(target) == target with { SitesWithDistantCrew = 1 },
                "Only the targeted workplace had a nearby volunteer");
            Require(review(target with { Sites = [new BurnSite(Guid.NewGuid(), target.Sites[0].Cell)] }).SitesWithDistantCrew == 0,
                "A distant volunteer hid a second workplace in range");
            BucketWalkBench.EndKeeperShift(worker.GetComponent<WorkerWorkingHours>());
            Require(review(target) == target with { SitesWithoutBrigadeStaff = 1 } && FireResponseCoverage.OnWatch(bell),
                "A fresh burn review must exclude both the target and the off-duty crew");
            Require(bell.Staffing == new BrigadeStaffing(2, 2), "Review changed the panel survey");
            bell.BeginSurvey();
            Require(bell.Staffing == new BrigadeStaffing(2, 1), "The next survey missed the shift change");
        }
        finally
        {
            roster.Workplaces.Remove(id, donor);
            bell.BeginSurvey();
            UnityEngine.Object.DestroyImmediate(workerHost);
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static Worker Volunteer(GameObject host, Workplace jobs, FireBellRoster roster)
    {
        var runner = Empty<Worker>();
        var shift = Empty<WorkerWorkingHours>();
        var navigator = Empty<Navigator>();
        var actor = new BorrowedDutyExecutor(null, null, null, null, roster);
        Bind(host, runner, shift, actor, navigator, Empty<Enterer>());
        Set(navigator, "_blockService", WalkRig.EmptyBlocks(new Vector3Int(40, 12, 5)));
        Set(actor, "_navigator", navigator);
        host.transform.position = new Vector3(0.5f, 2, 4.5f);
        Set(shift, "_ignoreWorkingHours", true);
        Set(runner, "<Workplace>k__BackingField", jobs);
        runner.EnableComponent();
        return runner;
    }

    private static Worker Assign(GameObject host, Workplace workplace, Enterable building, Inventory pack = null)
    {
        var worker = Empty<Worker>();
        var hours = Empty<WorkerWorkingHours>();
        var entry = Empty<Enterer>();
        if (pack == null) Bind(host, worker, hours, entry);
        else
        {
            var gear = new WardenEquipment(null);
            Bind(host, worker, hours, entry, gear, pack, new Inventories());
            ConfigureStorage(pack, Goods("Water"), "Water", "Wildfire.WardenEquipment");
            gear.InitializeInventory(pack);
        }
        Set(hours, "_ignoreWorkingHours", true);
        Set(worker, "<Workplace>k__BackingField", workplace);
        Set(entry, "<CurrentBuilding>k__BackingField", building);
        worker.EnableComponent();
        return worker;
    }
}
