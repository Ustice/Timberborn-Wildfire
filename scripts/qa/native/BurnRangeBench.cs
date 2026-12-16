using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.EnterableSystem;
using Timberborn.InventorySystem;
using Timberborn.GameDistricts;
using Timberborn.Navigation;
using Timberborn.WorkSystem;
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
        var donorHost = new GameObject("Workplace");
        var bellHost = new GameObject("Bell");
        var stationHost = new GameObject("Warden");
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
            var bellPause = Empty<PausableBuilding>();
            var bellJobs = Empty<Workplace>();
            var bellAccess = Empty<Accessible>();
            var bellEntity = Empty<EntityComponent>();
            var bellId = Guid.NewGuid();
            Set(bellEntity, "<EntityId>k__BackingField", bellId);
            var gate = Empty<Enterable>();
            var keepers = new List<Worker>();
            Set(bellJobs, "_assignedWorkers", keepers);
            Bind(bellHost, local, gate, bell, bellRange, bellPause, bellJobs, bellEntity, Empty<BlockObject>(), Empty<BuildingAccessible>());
            Set(bellAccess, "_accesses", new List<Vector3> { new(0.5f, 2, 4.5f) });
            Set(bell, "<Access>k__BackingField", bellAccess);
            Set(bell, "<Workplace>k__BackingField", bellJobs);
            Set(bell, "<Finished>k__BackingField", true);
            bellJobs.EnableComponent();
            bellRange.Awake();

            var station = new WardenStation();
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
            Bind(stationHost, station, stationRange, stationDistrict, Empty<PausableBuilding>(), jobs, Empty<EntityComponent>(),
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
            int Outside() => coverage.Review(grid, sites).Outside;
            string Alert(int site) => coverage.AlertKey(grid, sites[site].Cell);
            Require(Outside() == 4 && Alert(1) == "Wildfire.FireAlert.Outside", "Unfinished ranges counted");
            bellRange.OnEnterFinishedState();
            Require(Outside() == 2, "Bell edge mismatch");
            stationRange.OnEnterFinishedState();
            Require(Outside() == 1, "Overlapping ranges double counted or ignored elevation");
            Require(coverage.Review(grid, sites) == (1, 3, 0, 0, 0), "Empty stations looked staffed");
            Require(Alert(1) == "Wildfire.FireAlert.Unstaffed" && Alert(2) == "Wildfire.FireAlert.Outside",
                "Fire warning missed vertical range or staffing");
            Require(coverage.AlertKey(grid, sites[1].Cell, true) == "Wildfire.BuildingFire.Unstaffed" &&
                coverage.AlertKey(grid, sites[2].Cell, true) == "Wildfire.BuildingFire.Outside",
                "Building fire warning lost vertical range or staffing");
            Set(local, "<District>k__BackingField", (DistrictCenter)null);
            Require(coverage.Review(grid, sites) == (1, 2, 0, 0, 1) &&
                Alert(0) == "Wildfire.FireAlert.Disconnected" && Alert(1) == "Wildfire.FireAlert.Unstaffed",
                "A disconnected bell hid a connected station or a broken path");
            Set(stationDistrict, "<District>k__BackingField", (DistrictCenter)null);
            Require(coverage.Review(grid, sites) == (1, 0, 0, 0, 3) &&
                coverage.AlertKey(grid, sites[3].Cell, true) == "Wildfire.BuildingFire.Disconnected",
                "A disconnected station looked staffed");
            Set(local, "<District>k__BackingField", district);
            Set(stationDistrict, "<District>k__BackingField", district);
            var pack = Empty<Inventory>();
            wardens.Add(Assign(wardenHost, jobs, null, pack));
            Require(coverage.Review(grid, sites) == (1, 1, 2, 0, 0) && Alert(1) == "Wildfire.FireAlert.NoWater",
                "An empty station looked supplied or lost its on-duty worker");
            supply.GiveExisting(WardenEquipment.Bucket);
            Require(coverage.Review(grid, sites) == (1, 1, 0, 0, 0), "On-shift Warden missed shared edge");
            Require(Alert(1) == "Wildfire.FireAlert.Warden" && Alert(0) == "Wildfire.FireAlert.Unstaffed",
                "An unstaffed bell hid the overlapping Warden");
            supply.TakeExisting(WardenEquipment.Bucket);
            pack.GiveExisting(WardenEquipment.Bucket);
            Require(coverage.Review(grid, sites) == (1, 1, 0, 0, 0) && Alert(3) == "Wildfire.FireAlert.Warden",
                "A loaded Warden needed a second water at the station");
            pack.TakeExisting(WardenEquipment.Bucket);
            keepers.Add(Assign(keeperHost, bellJobs, gate));
            var donor = new FireBrigadeWorkplace(roster);
            var membership = Empty<DistrictBuilding>();
            Bind(donorHost, donor, membership);
            roster.Workplaces.Register(Guid.NewGuid(), donor);
            Set(donor, "<Supported>k__BackingField", true);
            Set(membership, "<District>k__BackingField", district);
            Require(coverage.Review(grid, sites) == (1, 0, 2, 1, 0) && Alert(0) == "Wildfire.FireBell.NoParticipation",
                "A protected workplace looked like a volunteer");
            donor.SetVolunteers(true);
            Set(membership, "<District>k__BackingField", Empty<DistrictCenter>());
            Require(Alert(0) == "Wildfire.FireBell.NoParticipation", "A neighboring district supplied the brigade");
            Set(membership, "<District>k__BackingField", district);
            Require(coverage.Review(grid, sites) == (1, 0, 1, 0, 0) && Alert(1) == "Wildfire.FireAlert.Keeper",
                "A dry Warden hid the staffed bell");
            supply.GiveExisting(WardenEquipment.Bucket);
            Require(coverage.Review(grid, sites) == (1, 0, 0, 0, 0), "Keeper at the bell overlooked");
            Require(Alert(0) == "Wildfire.FireAlert.Keeper", "Fire warning missed the keeper");
            keepers.Clear();
            Set(bellPause, "<Paused>k__BackingField", true);
            Require(Outside() == 2, "Paused bell counted");
            accesses.Clear();
            Require(Outside() == 4, "Stale Warden access");
            accesses.Add(new Vector3(36.5f, 2, 4.5f));
            Set(bellPause, "<Paused>k__BackingField", false);
            Require(Outside() == 1, "Restored stations ignored");
            stationRange.OnExitFinishedState();
            Require(Outside() == 2, "Retired station counted");
            Require(coverage.Review(grid, new[] { new BurnSite(bellId, grid.ToIndex(0, 4, 2)) }) == (1, 0, 0, 0, 0),
                "A targeted bell protected its own burn");
            coverage.Unload();
            Require(Outside() == 4, "Retained ranges after unload");
            Debug.Log("BENCH burn review shared edge, staffing, height, pause, exit, target and access changes");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(donorHost);
            UnityEngine.Object.DestroyImmediate(keeperHost);
            UnityEngine.Object.DestroyImmediate(wardenHost);
            UnityEngine.Object.DestroyImmediate(bellHost);
            UnityEngine.Object.DestroyImmediate(stationHost);
        }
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
