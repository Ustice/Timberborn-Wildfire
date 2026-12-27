using Timberborn.BehaviorSystem;
using Timberborn.BlockingSystem;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.Stockpiles;
using Timberborn.StatusSystem;
using Wildfire.Timberborn.FireSafety;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private readonly WaterBench dryShore;
    private bool offeredShoreWhenFull;
    private Inventory tank;
    private SingleGoodAllower filter;
    private GameObject tankHost;
    private BrigadeReport whileReserved;
    private readonly Vector3 tankDoor = new(1.5f, 1, 1.5f);

    private void SetupTank(EntityRegistry registry, DistrictCenter district, DistrictInventoryRegistry stores, SerializedEntity saved)
    {
        tankHost = new GameObject("Tank");
        tank = WaterTank(tankHost, district, tankDoor, registry, saved);
        if (saved != null) tank.Load(new EntityLoader(saved));
        else tank.GiveExisting(new GoodAmount("Water", 30));
        stores.Add(tank);
        Require(stores.ActiveInventoriesWithStock("Water").Contains(tank), "Tank invisible in district");
    }

    internal static Inventory WaterTank(GameObject tankHost, DistrictCenter district, Vector3 tankDoor,
        EntityRegistry registry = null, SerializedEntity saved = null)
    {
        var owner = Entity(saved);
        var tank = Empty<Inventory>();
        var storage = Empty<Stockpile>();
        var service = Empty<DistrictBuilding>();
        var access = Empty<Accessible>();
        var validator = Empty<Emptiable>();
        BindWithLookups(tankHost, new[] { typeof(IInventoryValidator) },
            owner, service, new TemplateSpec { TemplateName = "SmallTank.Folktails" }, storage, validator,
            new BlockableObject(), tank, new Inventories(), access, Empty<OwnedStructureFireStatus>());
        var status = tank.GetComponent<OwnedStructureFireStatus>();
        Set(status, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
        Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
        Set(storage, "<Inventory>k__BackingField", tank);
        Set(service, "<District>k__BackingField", district);
        Set(access, "_accesses", new List<Vector3> { tankDoor });
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        access.EnableComponent();
        validator.EnableComponent();
        registry?.AddEntity(owner);
        ConfigureStorage(tank, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"), "Stockpile", 30);
        Set(tank, "<PublicInput>k__BackingField", true);
        Set(tank, "<PublicOutput>k__BackingField", true);
        return tank;
    }

    private void CheckReturnOrder()
    {
        var district = tank.GetComponent<DistrictBuilding>().District;
        var stores = district.GetComponent<DistrictInventoryRegistry>();
        var origin = actor.ResponseOrigin;
        var other = new GameObject("Second return tank");
        var second = WaterTank(other, district, tankDoor);
        stores.Add(second);
        try
        {
            // Both entrances lie on the same tile. Keep the first native
            // inventory on ties, then move the runner-up closer.
            var order = new List<Inventory>();
            foreach (var item in stores.ActiveInventoriesWithCapacity("Water"))
                if (item == tank || item == second) order.Add(item);
            Require(order.Count == 2 && actor.FindReturnInventory(origin, bell) == order[0],
                "Equal return points lost district order");
            var near = origin + Vector3.left;
            Require((tankDoor - origin).sqrMagnitude > 1, "Expected a distant first tank");
            var nearer = order[1];
            var access = nearer.GetComponent<Accessible>();
            Set(access, "_accesses", new List<Vector3> { near });
            try
            {
                Require(actor.FindReturnInventory(origin, bell) == nearer, "Skipped closer return tank");
                var remaining = new GoodAmount("Water", nearer.UnreservedCapacity("Water"));
                nearer.ReserveCapacity(remaining);
                Require(actor.FindReturnInventory(origin, bell) == order[0], "Counted a reserved tank");
                nearer.UnreserveCapacity(remaining);
                Require(actor.FindReturnInventory(origin, bell) == nearer, "Did not reconsider reopened tank");
            }
            finally { Set(access, "_accesses", new List<Vector3> { tankDoor }); }
            Debug.Log("BENCH return order followed tied, nearer, reserved and reopened tanks");
        }
        finally
        {
            stores.Remove(second);
            UnityEngine.Object.DestroyImmediate(other);
        }
    }

    private void DispatchTank(Workplace workplace, bool compare)
    {
        var crews = bell.Mobilization;
        bell.AllowTankWater = true;
        bell.Load(new EntityLoader(new SerializedEntity(Guid.NewGuid(), "Bell")));
        crews.UpdateSingleton();
        offeredShoreWhenFull = crews.IsArmedAt(workplace);
        Require(!bell.AllowTankWater && (!offeredShoreWhenFull || compare) &&
            tank.UnreservedAmountInStock("Water") == 30 && !actor.HasReservations,
            $"Full tank volunteered without permission, {bell.Standby}");
        if (offeredShoreWhenFull)
        {
            // Timberborn leaves the physical stock and nominal inputs alone
            // while an emptied filter prevents any future water delivery.
            filter = Empty<SingleGoodAllower>();
            Set(filter, "_inventory", tank);
            Set(tank, "_goodDisallower", filter);
            filter.Allow("Water");
            Require(BrigadeStorage.AcceptsReturns(tank), "Full water tank did not accept future returns");
            CheckStorageTarget();
            filter.Disallow();
            Require(!crews.TryOffer(workplace, actor) && !actor.HasReservations &&
                actor.FindReturnInventory(actor.ResponseOrigin, bell) == null && !BrigadeStorage.HasStorageForTrip(bell),
                "An obsolete water filter authorized the shore trip");
            bell.Returns.TakeExisting(WardenEquipment.Bucket);
            Require(actor.FindReturnInventory(actor.ResponseOrigin, bell) == bell.Returns &&
                BrigadeStorage.HasStorageForTrip(bell), "Free bell space did not restore a return route");
            bell.Returns.GiveExisting(WardenEquipment.Bucket);
            Require(tank.AmountInStock("Water") == 30, "Changing filters moved water");
            filter.Allow("Water");
        }
        bell.AllowTankWater = true;
        Set(crews, "_nextRefresh", 0f);
        crews.UpdateSingleton();
        Require(crews.IsArmedAt(workplace), "No spare water offered");
        if (compare)
        {
            // Now test an open tank just above the reserve floor. A stock
            // reservation should affect only the backup offer.
            tank.TakeExisting(new GoodAmount("Water", 14));
            CheckStorageTarget();
            CheckReturnOrder();
            Require(actor.FindReturnInventory(actor.ResponseOrigin, bell) == tank, "Return space missing");
            Require(BackupTanks.Survey(bell)?.Available == 1, "Open 16/30 tank missed");
            var closure = new global::Wildfire.Timberborn.FireSafety.ConstructionFireBlock(tank.GetComponent<BlockableObject>());
            closure.SetBlocked(true);
            Require(BackupTanks.Survey(bell)?.Available == 0, "Heat-closed tank counted as available");
            Require(actor.FindReturnInventory(actor.ResponseOrigin, bell) == null &&
                !BrigadeStorage.HasStorageForTrip(bell), "Closed tank still counted for bucket storage");
            Set(crews, "_nextRefresh", 0f);
            crews.UpdateSingleton();
            var blocked = crews.Observe(bell);
            Require(blocked is { Pending: 0, Standby: BellStandby.NoStorage } && !actor.HasReservations,
                $"Tank backup hid the missing return route: {blocked}");
            closure.SetBlocked(false);
            tank.ReserveStock(WardenEquipment.Bucket);
            Require(BackupTanks.Survey(bell)?.Available == 0, "Reserved drinking water counted twice");
            Set(crews, "_nextRefresh", 0f);
            crews.UpdateSingleton();
            whileReserved = crews.Observe(bell);
            tank.UnreserveStock(WardenEquipment.Bucket);
            Require(BackupTanks.Survey(bell)?.Available == 1, "Released reserve was not reflected");
            Set(crews, "_nextRefresh", 0f);
            crews.UpdateSingleton();
            Require(crews.TryOffer(workplace, actor), $"No offer after opening space: {bell.Standby}");
            return;
        }
        CheckTankQueue(pending: true);
        var trial = new BorrowedDutyFixture(resources);
        var provider = new BrigadeOfferProvider(crews, trial);
        var live = provider.Get();
        bell.AllowTankWater = false;
        Require(!live.IsArmedAt(workplace) && !live.TryOffer(workplace, actor), "Accepted revoked offer");

        // Simulate opt-in after constructing the player jobs. Only the new
        // jobs should see this offer, whose destination exceeds the walk limit.
        Set(trial, "<AdmissionsEnabled>k__BackingField", true);
        var exercise = provider.Get();
        var departure = host.transform.position;
        trial.Arm(workplace, departure + Vector3.right * 20);
        Require(exercise.IsArmedAt(workplace) && !live.IsArmedAt(workplace), "Trial leaked into player jobs");
        bell.AllowTankWater = true;
        host.transform.position += Vector3.right;
        Require(!crews.TryOffer(workplace, actor) && !actor.ReturnAssigned && tank.AmountInStock("Water") == 30,
            "Backup permission transferred to an unsurveyed position");
        host.transform.position = departure;
        Require(live.IsArmedAt(workplace) && exercise.TryOffer(workplace, actor),
            $"Declined trial blocked backup, {bell.Standby}");
        Require(!live.IsArmedAt(workplace) && exercise.IsArmedAt(workplace), "Wrong offer consumed");
        trial.Disarm();
        Require(!exercise.IsArmedAt(workplace), "Disarmed trial still has priority");
        Require(crews.Observe(bell).FetchingTank, "Panel missed tank pickup");
        Require(actor.PendingTank == tank && actor.PendingIntake == null && !actor.HasReservations &&
            tank.UnreservedAmountInStock("Water") == 30, "Claimed water before arrival");
    }

    // Ask the coverage planner if another volunteer can draw. At 16/30,
    // exactly one bucket is available above the settlement reserve.
    private void CheckTankQueue(bool pending)
    {
        bool CanDraw() => bell.Mobilization.WaterAccess(bell, bell.Access.Accesses[0]).Contains(tankDoor);
        var held = new GoodAmount("Water", tank.UnreservedAmountInStock("Water") - 17);
        tank.ReserveStock(held);
        Require(CanDraw(), "Double counted the first bucket at 17/30");
        tank.ReserveStock(WardenEquipment.Bucket);
        Require(CanDraw() == !pending, $"Wrong spare water at 16/30 with pending={pending}");
        tank.UnreserveStock(WardenEquipment.Bucket);
        tank.UnreserveStock(held);
    }

    private void Fetch()
    {
        Require(bucket.IsEmpty && !actor.TryPrepareWaterApplication(out _, out _), "Early throw before pickup");
        speed.Tick();
        rig.Walker.Tick();
        Require(actor.Tick(.01f) == ExecutorStatus.Running, "Water trip cancelled: " + actor.WaterAbortReason);
        rig.Mover.Tick();
    }

    private void ReachSupply()
    {
        for (int i = 0; i < 90 && actor.Phase == BorrowedDutyPhase.FetchingWater; i++) Fetch();
    }

    private ExecutorStatus FinishReturnWalk()
    {
        var status = ExecutorStatus.Running;
        for (int i = 0; i < 90 && status == ExecutorStatus.Running; i++)
        {
            speed.Tick();
            rig.Walker.Tick();
            status = actor.Tick(.01f);
            rig.Mover.Tick();
        }
        return status;
    }

    private void CancelBeforePickup(bool reserved)
    {
        Fetch();
        if (reserved) tank.ReserveStock(new GoodAmount("Water", 15));
        else bell.AllowTankWater = false;
        var status = actor.Tick(.01f);
        Require(status == ExecutorStatus.Running && actor.Phase == BorrowedDutyPhase.Returning &&
            actor.PendingTank == null && bucket.IsEmpty, "Failed to start retreat");
        CheckAssignment(BucketDuty.Return);
        status = FinishReturnWalk();
        Require(status == ExecutorStatus.Success && actor.Phase == BorrowedDutyPhase.Idle &&
            actor.WaterAbortReason == "tank_unavailable" && actor.PendingTank == null && !actor.HasReservations &&
            !recovery.ReturnAssigned && bucket.IsEmpty && tank.AmountInStock("Water") == 30 &&
            tank.UnreservedAmountInStock("Water") == (reserved ? 15 : 30),
            $"Failed to stand down before pickup, {actor.Phase} {actor.WaterAbortReason}");
        CheckAssignment(BucketDuty.None);
    }

    private static void CompareSupplies(string directory, float depth, bool useTank, float contamination = 0)
    {
        using var pond = new WaterBench(depth, contamination);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        using var ledger = new BellWaterLedger();
        Require(worker.offeredShoreWhenFull == !useTank,
            "Full tank changed a shore offer or supplied a bucket without permission");
        ledger.Tank(worker.tank);
        ledger.Volunteer(worker.actor);
        Require(useTank
            ? worker.whileReserved is { Pending: 0, Standby: BellStandby.NoBackup }
            : worker.whileReserved.Pending == 1,
            $"One reserved drink should block only the tank: {worker.whileReserved}");
        Require(worker.tank.UnreservedAmountInStock("Water") == 16 && !worker.actor.HasReservations &&
            worker.bucket.IsEmpty && (useTank
                ? worker.actor.PendingTank == worker.tank && worker.actor.PendingIntake == null
                : worker.actor.PendingIntake == new Vector3Int(7, 6, 1) && worker.actor.PendingTank == null),
            $"Unexpected choice for depth {depth}: {worker.actor.PendingIntake}, tank {worker.actor.PendingTank != null}");
        worker.ReachSupply();
        if (!useTank)
        {
            Require(worker.actor.Phase == BorrowedDutyPhase.AwaitingCredit, "Missing natural intake");
            pond.CompleteDemand();
            Require(worker.bucket.IsEmpty, "Got a bucket before native credit");
            pond.CompleteDemand();
        }
        Require(worker.actor.Phase == BorrowedDutyPhase.ApproachingFire &&
            worker.bucket.AmountInStock("Water") == 1 &&
            worker.tank.UnreservedAmountInStock("Water") == (useTank ? 15 : 16) &&
            Mathf.Approximately(pond.RemainingWater, useTank ? depth : depth - .2f),
            $"Wrong debit for {depth}: {worker.actor.Phase}, water {pond.RemainingWater}");
        worker.Walk(1);
        var name = !useTank ? "clean" : contamination > 0 ? "tainted" : "shallow";
        ledger.Save(Path.Combine(directory, $"water-{name}.txt"));
    }

    // Round-trip only the executor. Keep the live pond, inventory and
    // native manager so a pending intake request settles on its original owner.
    private void ReloadExecutor()
    {
        var record = new SerializedEntity(owner.EntityId, "Bucket");
        actor.Save(new EntitySaver(record));
        actor.Load(new EntityLoader(record));
        actor.PostInitializeEntity();
    }

    private void RestoreAtBank(bool workerFirst)
    {
        ReloadExecutor();
        Require(actor.Rejoining && actor.PendingIntake != null && actor.ReturnAssigned,
            "Lost pending shore pickup on load");
        if (workerFirst) Fetch();
    }

    private static void ResumeBeforeWorkerTick()
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var runner = worker.actor;
        worker.ReachSupply();
        pond.CompleteDemand();
        Require(runner.Phase == BorrowedDutyPhase.AwaitingCredit && worker.bucket.IsEmpty, "No pending demand");

        float hours = runner.ElapsedHours;
        worker.RestoreAtBank(workerFirst: false);
        Require(!runner.TryPrepareWaterApplication(out _, out _) && runner.Rejoining, "Fire took the bank plan");
        pond.CompleteDemand();
        Require(!runner.Rejoining && runner.Phase == BorrowedDutyPhase.ApproachingFire &&
            runner.ElapsedHours == hours && worker.bucket.AmountInStock("Water") == 1 &&
            Mathf.Approximately(pond.RemainingWater, .3f), "Credit failed to resume the saved pickup");

        worker.ReachFire(1);
        hours = runner.ElapsedHours;
        worker.ReloadExecutor();
        pond.CompleteDemand();
        Require(runner.Rejoining && runner.PendingIntake == null && runner.ReturnAssigned, "Water took the fire plan");
        Require(runner.TryPrepareWaterApplication(out var input, out var commit) &&
            input.CellIndex == worker.fire && input.AddWater == 3 && !runner.Rejoining &&
            runner.ElapsedHours == hours && worker.bucket.AmountInStock("Water") == 1, "Lost the saved throw");
        commit();
        Require(runner.Phase == BorrowedDutyPhase.Returning && worker.bucket.IsEmpty && !runner.ReturnAssigned &&
            !runner.TryPrepareWaterApplication(out _, out _) && Mathf.Approximately(pond.RemainingWater, .3f) &&
            worker.tank.AmountInStock("Water") == 16, "Repeated or misdirected payment");
        Debug.Log("BENCH resumed shore credit and throw before worker ticks, one bucket spent");
    }

    // Arrival and payment happen on different clocks. Displace a volunteer
    // during that gap at each end of a shore trip.
    private static void LeaveBankBeforeCredit()
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var start = worker.host.transform.position;
        worker.ReachSupply();
        Require(worker.actor.Phase == BorrowedDutyPhase.AwaitingCredit, "Not waiting on the bank");
        worker.host.transform.position = start;
        pond.CompleteDemand();
        Require(worker.actor.Tick(.01f) == ExecutorStatus.Running &&
            worker.actor.Phase == BorrowedDutyPhase.Returning && worker.actor.WaterAbortReason == "source_arrival_lost",
            "Displaced volunteer did not turn back at the bank");
        pond.CompleteDemand();
        Require(worker.bucket.IsEmpty && !worker.actor.ReturnAssigned && !worker.actor.HasReservations &&
            Mathf.Approximately(pond.RemainingWater, .5f), "Lost water or held a reservation after leaving the bank");
    }

    private static void LeaveFireBeforeThrow()
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var start = worker.host.transform.position;
        worker.ReachSupply();
        pond.CompleteDemand();
        pond.CompleteDemand();
        worker.ReachFire(1);
        worker.host.transform.position = start;
        Require(!worker.actor.TryPrepareWaterApplication(out _, out _), "Allowed a throw away from the fire");
        Require(worker.actor.Tick(.01f) == ExecutorStatus.Success && worker.actor.Phase == BorrowedDutyPhase.Idle &&
            worker.actor.WaterAbortReason == "fire_arrival_lost" && worker.actor.RetainedWater &&
            worker.bucket.AmountInStock("Water") == 1 && worker.recovery.RecoveryReady &&
            Mathf.Approximately(pond.RemainingWater, .3f), "Displaced thrower lost the paid bucket or its return");
    }

    private static void LostReturnTank(bool filled)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        worker.ReachSupply();
        pond.CompleteDemand();
        if (filled)
        {
            pond.CompleteDemand();
            worker.ReachFire(1);
        }
        var runner = worker.actor;
        Require(worker.recovery.ReturnDestination == worker.tank, "Wrong return tank");
        UnityEngine.Object.DestroyImmediate(worker.tankHost);
        Require(!worker.tank && runner.TryPrepareWaterApplication(out _, out _) == filled,
            "Unexpected throw eligibility before saving");

        var record = new SerializedEntity(worker.owner.EntityId, "Bucket");
        worker.recovery.Save(new EntitySaver(record));
        worker.recovery.Load(new EntityLoader(record));
        worker.ReloadExecutor();
        Require(worker.recovery.ReturningBucket && worker.recovery.ReturnDestination is null,
            "Lost bucket assignment after demolition");
        if (filled) worker.Walk(1);
        else
        {
            pond.CompleteDemand();
            Require(runner.Tick(.01f) == ExecutorStatus.Success && !runner.ReturnAssigned && worker.bucket.IsEmpty,
                "Restored shore worker took water without a return store");
        }
        Require(Mathf.Approximately(pond.RemainingWater, filled ? .3f : .5f), "Wrong pond and intake balance");
        Debug.Log($"BENCH demolished return tank before reload, delivered={filled}");
    }

    private enum BankReload { None, WorkerFirst, CreditFirst }

    private static void CancelAtBank(bool requested, BankReload reload = BankReload.None)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        worker.bell.AllowTankWater = false;
        worker.ReachSupply();
        Require(worker.actor.Phase == BorrowedDutyPhase.AwaitingCredit, "No worker at bank");
        if (requested) pond.CompleteDemand();
        worker.filter.Disallow();
        if (reload != BankReload.None) worker.RestoreAtBank(reload == BankReload.WorkerFirst);
        pond.CompleteDemand();
        pond.CompleteDemand();
        Require(worker.bucket.IsEmpty && worker.actor.Phase == BorrowedDutyPhase.Returning &&
            !worker.actor.ReturnAssigned && worker.actor.WaterAbortReason == "return_unavailable" &&
            !worker.actor.HasReservations && worker.tank.AmountInStock("Water") == 16 &&
            Mathf.Approximately(pond.RemainingWater, .5f),
            $"Closed tank during shore pickup reload={reload} requested={requested} phase={worker.actor.Phase} water={pond.RemainingWater}");
        Debug.Log($"BENCH withdrew water filter at the bank reload={reload} requested={requested}, retained pond and intake water");
    }

    private static void CancelAtFullTank()
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        worker.tank.GiveExisting(new GoodAmount("Water", 14));
        worker.bell.AllowTankWater = false;
        worker.ReachSupply();
        Require(worker.actor.Phase == BorrowedDutyPhase.AwaitingCredit, "No shore pickup with full tanks");
        pond.CompleteDemand();
        pond.CompleteDemand();
        Require(worker.bucket.AmountInStock("Water") == 1 && worker.actor.Phase == BorrowedDutyPhase.ApproachingFire,
            "Shore water did not reach the bucket");
        worker.actor.RequestCancel();
        Require(worker.actor.Tick(.01f) == ExecutorStatus.Success && worker.actor.Phase == BorrowedDutyPhase.Idle &&
            worker.actor.RetainedWater && worker.recovery.RecoveryReady && worker.recovery.ReturnDestination == worker.tank &&
            !worker.actor.HasReservations && !worker.TryResumeReturn() &&
            worker.bucket.AmountInStock("Water") == 1 && worker.tank.AmountInStock("Water") == 30,
            "Cancellation at a full tank lost a bucket, occupied a worker or forced a deposit");
        Debug.Log("BENCH cancelled shore trip retained one bucket without overfilling a full tank");
        worker.CheckReturnSpace(pond.Resources.WaterReturns);
        worker.RerouteFromReservedTank();
        Require(Mathf.Approximately(pond.RemainingWater, .3f), "Replanning debited the bank twice");
    }

    private void RerouteFromReservedTank()
    {
        tank.TakeExisting(WardenEquipment.Bucket);
        Require(tank.UnreservedCapacity("Water") == 1 && TryResumeReturn() &&
            recovery.ReturnDestination == tank, "Volunteer missed the last tank slot");
        Step();
        bell.Returns.TakeExisting(WardenEquipment.Bucket);
        tank.ReserveCapacity(WardenEquipment.Bucket);
        Require(actor.Tick(.01f) == ExecutorStatus.Success && rig.Walker.Stopped() &&
            actor.SelectedBucketDuty == BucketDuty.Holding && !actor.HasReservations &&
            actor.WaterStock == 1, "Volunteer kept walking to a tank booked by a hauler");
        Require(TryResumeReturn() && recovery.ReturnDestination == bell.Returns,
            "Volunteer did not switch to the available bell");

        var status = FinishReturnWalk();
        Require(status == ExecutorStatus.Success && bucket.IsEmpty && !actor.ReturnAssigned &&
            !actor.HasReservations && bell.Returns.AmountInStock("Water") == FireBellStation.BrigadeLimit &&
            tank.AmountInStock("Water") == 29 && tank.UnreservedCapacity("Water") == 0,
            "Rerouted bucket disturbed the hauler or missed the last bell slot");
        tank.UnreserveCapacity(WardenEquipment.Bucket);
        Require(resources.WaterReturns.HasRoom(tank), "Abandoned return still counted against the reopened tank");
        Debug.Log("BENCH volunteer yielded a tank slot to a hauler and returned shore water to the bell");
    }

    private void CheckReturnSpace(PendingWaterReturns arrivals)
    {
        var first = actor;
        var second = Empty<BorrowedDutyExecutor>();
        tank.TakeExisting(WardenEquipment.Bucket);
        Require(arrivals.TryStart(first, tank) && !arrivals.TryStart(second, tank) &&
            tank.HasUnreservedCapacity(WardenEquipment.Bucket), "One opening attracted two return trips or blocked hauling");
        tank.TakeExisting(WardenEquipment.Bucket);
        Require(arrivals.TryStart(second, tank) && !arrivals.HasRoom(tank), "Missed a second opening");
        arrivals.Finish(first);
        Require(arrivals.HasRoom(tank), "Cancelled trip blocked the next volunteer");
        tank.ReserveCapacity(WardenEquipment.Bucket);
        Require(!arrivals.HasRoom(tank), "Ignored a native delivery reservation");
        tank.UnreserveCapacity(WardenEquipment.Bucket);
        arrivals.Finish(second);
        tank.GiveExisting(new GoodAmount("Water", 2));
        Debug.Log("BENCH counted returning volunteers and native reservations against free space");
    }

    private void CheckAssignment(BucketDuty duty)
    {
        var (away, selected) = site.GetComponent<FireBrigadeWorkplace>().ObserveVolunteers();
        Require(actor.SelectedBucketDuty == duty, $"Unexpected selected volunteer duty {actor.SelectedBucketDuty}, expected {duty}");
        bool active = duty is not (BucketDuty.Holding or BucketDuty.None);
        Require(away == (active ? 1 : 0) && ReferenceEquals(selected, active ? actor : null),
            $"Incorrect workplace assignment during {duty}");
    }

    private static void TankTrip(string phase, string directory)
    {
        string outbound = Path.Combine(directory, "tank-pickup.json");
        string loaded = Path.Combine(directory, "tank-bucket.json");
        if (phase == "save")
        {
            ResumeBeforeWorkerTick();
            LostReturnTank(filled: false);
            LostReturnTank(filled: true);
            LeaveBankBeforeCredit();
            LeaveFireBeforeThrow();
            Debug.Log("BENCH displacement before intake or throw preserved the pond or a full bucket for return");
            CancelAtBank(false);
            CancelAtBank(true);
            CancelAtBank(false, BankReload.WorkerFirst);
            CancelAtBank(true, BankReload.CreditFirst);
            CancelAtFullTank();
            CompareSupplies(directory, .125f, useTank: true);
            CompareSupplies(directory, .5f, useTank: true, contamination: .01f);
            CompareSupplies(directory, .5f, useTank: false);
            Debug.Log("BENCH tank backup used only for shallow or tainted pond, clean shore paid first");
            using var worker = new BucketWalkBench(backup: true);
            worker.Fetch();
            Require(worker.actor.Phase == BorrowedDutyPhase.FetchingWater && worker.bucket.IsEmpty, "Not fetching");
            worker.CheckAssignment(BucketDuty.Fetch);
            worker.CheckTankQueue(pending: true);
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
            worker.CheckAssignment(BucketDuty.Fetch);
            Require(worker.bell.AllowTankWater && worker.actor.PendingTank == worker.tank, "Lost permission or tank");
            worker.CheckTankQueue(pending: true);
            worker.ReachSupply();
            Require(worker.actor.Phase == BorrowedDutyPhase.ApproachingFire && worker.bucket.AmountInStock("Water") == 1 &&
                worker.tank.AmountInStock("Water") == 29 && worker.actor.PendingTank == null && !worker.bell.Mobilization.Observe(worker.bell).FetchingTank,
                $"Failed to collect, {worker.actor.Phase} {worker.actor.WaterAbortReason}");
            worker.CheckAssignment(BucketDuty.Deliver);
            worker.CheckTankQueue(pending: false);
            worker.Save(loaded);
            worker.Walk(2);
            Debug.Log("BENCH tank backup collected and spent once after restart");
            return;
        }
        using (var recalled = new BucketWalkBench(ReadWorld(loaded), backup: true))
        {
            recalled.actor.RequestCancel();
            recalled.ExpectReturn(null);
            recalled.CheckAssignment(BucketDuty.Holding);
            Require(recalled.tank.AmountInStock("Water") == 29 && recalled.recovery.ReturnDestination == recalled.tank,
                "Lost return to original tank");
        }
        using var resumed = new BucketWalkBench(ReadWorld(loaded), backup: true);
        resumed.CheckAssignment(BucketDuty.Deliver);
        resumed.CheckTankQueue(pending: false);
        resumed.bell.AllowTankWater = false;
        resumed.Walk(1);
        Require(resumed.tank.AmountInStock("Water") == 29, "Loaded worker withdrew twice");
        Debug.Log("BENCH tank backup retained a loaded bucket after policy change");
    }
}
