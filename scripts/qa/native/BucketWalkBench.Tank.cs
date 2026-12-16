using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.Common;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private Inventory tank;
    private GameObject tankHost;
    private readonly Vector3 tankDoor = new(1.5f, 1, 1.5f);

    private void SetupTank(EntityRegistry registry, DistrictCenter district, DistrictInventoryRegistry stores, SerializedEntity saved)
    {
        tankHost = new GameObject("Tank");
        var owner = Entity(saved);
        tank = Empty<Inventory>();
        var storage = Empty<Stockpile>();
        var service = Empty<DistrictBuilding>();
        var access = Empty<Accessible>();
        var validator = Empty<Emptiable>();
        BindWithLookups(tankHost, new[] { typeof(IInventoryValidator) },
            owner, service, new TemplateSpec { TemplateName = "SmallTank.Folktails" }, storage, validator,
            new BlockableObject(), tank, new Inventories(), access);
        Set(storage, "<Inventory>k__BackingField", tank);
        Set(service, "<District>k__BackingField", district);
        Set(access, "_accesses", new List<Vector3> { tankDoor });
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        access.EnableComponent();
        validator.EnableComponent();
        registry.AddEntity(owner);
        ConfigureStorage(tank, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"), "Stockpile", 30);
        Set(tank, "<PublicInput>k__BackingField", true);
        Set(tank, "<PublicOutput>k__BackingField", true);
        if (saved != null) tank.Load(new EntityLoader(saved));
        else tank.GiveExisting(new GoodAmount("Water", 30));
        var type = typeof(Inventory).Assembly.GetType("Timberborn.InventorySystem.InventoryRegistry", true);
        Set(stores, "_publicInventoryRegistry", Activator.CreateInstance(type, new List<string> { "Water" }.AsReadOnlyList()));
        stores.Add(tank);
        Require(stores.ActiveInventoriesWithStock("Water").Contains(tank), "Tank invisible in district");
    }

    private void DispatchTank(Workplace workplace)
    {
        var crews = bell.Mobilization;
        bell.AllowTankWater = true;
        bell.Load(new EntityLoader(new SerializedEntity(Guid.NewGuid(), "Bell")));
        crews.UpdateSingleton();
        Require(!crews.IsArmedAt(workplace) && !bell.AllowTankWater && bell.Standby == BellStandby.NoStorage,
            $"Full tank volunteered without permission, {bell.Standby}");
        bell.AllowTankWater = true;
        Set(crews, "_nextRefresh", 0f);
        crews.UpdateSingleton();
        Require(crews.IsArmedAt(workplace), "No spare water offered");
        bell.AllowTankWater = false;
        Require(!crews.IsArmedAt(workplace) && !crews.TryOffer(workplace, actor), "Accepted revoked offer");
        bell.AllowTankWater = true;
        Require(crews.IsArmedAt(workplace) && crews.TryOffer(workplace, actor), $"Missing backup, {bell.Standby}");
        Require(crews.Observe(bell).FetchingTank, "Panel missed tank pickup");
        Require(actor.PendingTank == tank && actor.PendingIntake == null && !actor.HasReservations &&
            tank.UnreservedAmountInStock("Water") == 30, "Claimed water before arrival");
    }

    private void Fetch()
    {
        Require(bucket.IsEmpty && !actor.TryPrepareWaterApplication(out _, out _), "Early tank throw");
        speed.Tick();
        rig.Walker.Tick();
        Require(actor.Tick(.01f) == ExecutorStatus.Running, "Tank response cancelled: " + actor.WaterAbortReason);
        rig.Mover.Tick();
    }

    private void CancelBeforePickup(bool reserved)
    {
        Fetch();
        if (reserved) tank.ReserveStock(new GoodAmount("Water", 15));
        else bell.AllowTankWater = false;
        var status = actor.Tick(.01f);
        Require(status == ExecutorStatus.Running && actor.Phase == BorrowedDutyPhase.Returning &&
            actor.PendingTank == null && bucket.IsEmpty, "Failed to start retreat");
        for (int i = 0; i < 90 && status == ExecutorStatus.Running; i++)
        {
            speed.Tick();
            rig.Walker.Tick();
            status = actor.Tick(.01f);
            rig.Mover.Tick();
        }
        Require(status == ExecutorStatus.Success && actor.Phase == BorrowedDutyPhase.Idle &&
            actor.WaterAbortReason == "tank_unavailable" && actor.PendingTank == null && !actor.HasReservations &&
            !recovery.ReturnAssigned && bucket.IsEmpty && tank.AmountInStock("Water") == 30 &&
            tank.UnreservedAmountInStock("Water") == (reserved ? 15 : 30),
            $"Failed to stand down before pickup, {actor.Phase} {actor.WaterAbortReason}");
    }

    private static void TankTrip(string phase, string directory)
    {
        string outbound = Path.Combine(directory, "tank-pickup.json");
        string loaded = Path.Combine(directory, "tank-bucket.json");
        if (phase == "save")
        {
            using var worker = new BucketWalkBench(backup: true);
            worker.Fetch();
            Require(worker.actor.Phase == BorrowedDutyPhase.FetchingWater && worker.bucket.IsEmpty, "Not fetching");
            worker.Save(outbound);
            Debug.Log("BENCH tank backup offer only by consent, saved en route");
            return;
        }
        if (phase == "load")
        {
            foreach (bool reserved in new[] { false, true })
            {
                using var stopped = new BucketWalkBench(ReadWorld(outbound), backup: true);
                stopped.CancelBeforePickup(reserved);
            }
            using var worker = new BucketWalkBench(ReadWorld(outbound), backup: true);
            Require(worker.bell.AllowTankWater && worker.actor.PendingTank == worker.tank, "Lost permission or tank");
            for (int i = 0; i < 90 && worker.actor.Phase == BorrowedDutyPhase.FetchingWater; i++) worker.Fetch();
            Require(worker.actor.Phase == BorrowedDutyPhase.ApproachingFire && worker.bucket.AmountInStock("Water") == 1 &&
                worker.tank.AmountInStock("Water") == 29 && worker.actor.PendingTank == null && !worker.bell.Mobilization.Observe(worker.bell).FetchingTank,
                $"Failed to collect, {worker.actor.Phase} {worker.actor.WaterAbortReason}");
            worker.Save(loaded);
            worker.Walk(2);
            Debug.Log("BENCH tank backup collected and spent once after restart");
            return;
        }
        using (var recalled = new BucketWalkBench(ReadWorld(loaded), backup: true))
        {
            recalled.actor.RequestCancel();
            recalled.ExpectReturn(null);
            Require(recalled.tank.AmountInStock("Water") == 29 && recalled.recovery.ReturnDestination == recalled.tank,
                "Lost return to original tank");
        }
        using var resumed = new BucketWalkBench(ReadWorld(loaded), backup: true);
        resumed.bell.AllowTankWater = false;
        resumed.Walk(1);
        Require(resumed.tank.AmountInStock("Water") == 29, "Loaded worker withdrew twice");
        Debug.Log("BENCH tank backup retained a loaded bucket after policy change");
    }
}
