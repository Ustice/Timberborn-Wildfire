using System.IO;
using Timberborn.BehaviorSystem;
using Timberborn.EnterableSystem;
using Timberborn.WalkingSystem;
using Timberborn.CharacterNavigation;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private void CheckStorageTarget()
    {
        var target = tank.GetComponent<EntityComponent>().EntityId;
        Require(CoveredWithout(Guid.NewGuid()), "Tank missed for an unrelated fire");
        Require(!CoveredWithout(target), "Planned burn relied on its own tank");
        bell.Returns.TakeExisting(WardenEquipment.Bucket);
        Require(CoveredWithout(target), "Tank ignition hid a usable bell");
        bell.Returns.GiveExisting(WardenEquipment.Bucket);
    }

    private bool CoveredWithout(Guid target)
    {
        var coverage = new FireResponseCoverage();
        coverage.Bells.Add(bell);
        var plan = new PlannedBurn(new[] { new BurnSite(target, fire) }, 0, 0, 0, 0, 0, 0, default, false);
        var review = coverage.Review(ResponseBoard.Grid, plan);
        Require(review == plan || review == plan with { SitesWithoutBucketStorage = 1 },
            "Unexpected change outside the storage review");
        return review.SitesWithoutBucketStorage == 0;
    }

    private GameObject spareHost;
    private FireBellStation spare;

    private void SetupSpareBell(EntityRegistry registry, DistrictCenter district, SerializedEntity saved)
    {
        spareHost = new GameObject("Second bell");
        spare = new FireBellStation(bell.Mobilization);
        var owner = Entity(saved);
        var jobs = Empty<Workplace>();
        var pause = Empty<PausableBuilding>();
        var service = Empty<DistrictBuilding>();
        var access = Empty<Accessible>();
        var validator = Empty<Emptiable>();
        spare.Returns = Empty<Inventory>();
        BindWithLookups(spareHost, new[] { typeof(IInventoryValidator) }, owner, service, spare, jobs, pause,
            new TemplateSpec { TemplateName = "Wildfire.FireBell.Folktails" }, validator,
            new BlockableObject(), spare.Returns, new Inventories(), access);
        registry.AddEntity(owner);
        Set(service, "<District>k__BackingField", district);
        Set(access, "_accesses", new List<Vector3> { new(2.5f, 1, .5f) });
        Set(access, "_accessibleValidators", new List<IAccessibleValidator>());
        Set(jobs, "_assignedWorkers", new List<Worker>());
        Set(spare, "<Workplace>k__BackingField", jobs);
        Set(spare, "<Access>k__BackingField", access);
        jobs.EnableComponent();
        validator.EnableComponent();
        access.EnableComponent();
        ConfigureStorage(spare.Returns, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"),
            "Wildfire.BucketReturns", FireBellStation.BrigadeLimit);
        Set(spare.Returns, "<PublicOutput>k__BackingField", true);
        if (saved != null) spare.Returns.Load(new EntityLoader(saved));
        spare.Returns.Disable();
        spare.OnEnterFinishedState();
    }

    private void DispatchWhileBusy(Workplace workplace, INavigationService navigation)
    {
        var other = new GameObject("Colleague at work");
        var cargo = Empty<Inventory>();
        var (busy, binding, _, _) = StaffRunner(other, Entity(null), cargo, workplace, navigation);
        var manager = busy.GetComponent<BehaviorManager>();
        var job = busy.GetComponent<WalkToPositionExecutor>();
        var colleague = busy.GetComponent<Worker>();
        var ready = actor.GetComponent<Worker>();
        Set(manager, "_runningExecutor", job);
        Set(workplace, "_assignedWorkers", new List<Worker> { colleague, ready });
        try
        {
            DispatchSpare(workplace);
            var crews = bell.Mobilization;
            Require(!crews.IsArmedAt(workplace) && !crews.TryOffer(workplace, busy) &&
                busy.Phase == BorrowedDutyPhase.Idle && !binding.ReturnAssigned && cargo.IsEmpty &&
                !string.IsNullOrEmpty(manager.RunningExecutor.Name), "Stole a busy worker or duplicated a trip");
            Debug.Log("BENCH coworker took the bucket while the first worker continued a native job");
        }
        finally
        {
            Set(workplace, "_assignedWorkers", new List<Worker> { ready });
            busy.DeleteEntity();
            UnityEngine.Object.DestroyImmediate(other);
        }
    }

    private void DispatchSpare(Workplace workplace)
    {
        var service = spare.GetComponent<DistrictBuilding>();
        var district = service.District;
        var pause = spare.GetComponent<PausableBuilding>();
        var validator = spare.GetComponent<Emptiable>();
        var crews = bell.Mobilization;
        void ExpectOverflow(bool available)
        {
            var destination = actor.FindReturnInventory(actor.ResponseOrigin, bell);
            Require(destination == (available ? spare.Returns : null) &&
                FireBellMobilization.HasBucketStorage(bell) == available &&
                CoveredWithout(Guid.NewGuid()) == available, "Inconsistent second bell storage");
        }

        ExpectOverflow(true);
        Require(!CoveredWithout(spare.GetComponent<EntityComponent>().EntityId),
            "A targeted second bell offered bucket storage");
        Set(pause, "<Paused>k__BackingField", true);
        ExpectOverflow(false);
        Set(pause, "<Paused>k__BackingField", false);
        Set(service, "<District>k__BackingField", Empty<DistrictCenter>());
        ExpectOverflow(false);
        Set(service, "<District>k__BackingField", district);
        spare.Returns.GiveExisting(new GoodAmount("Water", FireBellStation.BrigadeLimit));
        ExpectOverflow(false);
        spare.Returns.TakeExisting(WardenEquipment.Bucket);
        ExpectOverflow(true);
        bell.Returns.TakeExisting(WardenEquipment.Bucket);
        Require(actor.FindReturnInventory(actor.ResponseOrigin, bell) == bell.Returns, "Home bell lost priority");
        bell.Returns.GiveExisting(WardenEquipment.Bucket);

        Set(crews, "_nextRefresh", 0f);
        crews.UpdateSingleton();
        Require(crews.IsArmedAt(workplace), "No shore trip with room at a second bell");
        Set(validator, "<IsMarkedForEmptying>k__BackingField", true);
        ExpectOverflow(false);
        Require(!crews.TryOffer(workplace, actor) && !actor.HasReservations && bucket.IsEmpty &&
            spare.Returns.AmountInStock("Water") == FireBellStation.BrigadeLimit - 1,
            "A stale overflow offer moved water or launched a worker");
        Set(validator, "<IsMarkedForEmptying>k__BackingField", false);
        Set(crews, "_nextRefresh", 0f);
        crews.UpdateSingleton();
        var first = workplace.AssignedWorkers.First().GetComponent<BorrowedDutyExecutor>();
        Require(crews.IsArmedAt(workplace) && !crews.TryOffer(workplace, first) && crews.IsArmedAt(workplace),
            "Busy employee should leave the shore trip available");
        Require(crews.TryOffer(workplace, actor) && recovery.ReturnDestination == spare.Returns &&
            !actor.HasReservations && !bell.AllowTankWater, "Ready coworker could not take tankless shore trip");
    }

    // The native behavior manager releases ownership between jobs.
    private bool TryResumeReturn()
    {
        var manager = actor.GetComponent<BehaviorManager>();
        Set(manager, "_runningExecutor", null);
        if (!actor.TryRecoverWater()) return false;
        Set(manager, "_runningExecutor", actor);
        return true;
    }

    private static void OverflowTrip(string phase, string directory)
    {
        var loaded = Path.Combine(directory, "overflow-loaded.json");
        var returning = Path.Combine(directory, "overflow-returning.json");
        if (phase == "verify") RecoverWithoutSpare(returning);
        using var pond = new WaterBench(phase == "save" ? .5f : .3f, 0);
        var saved = phase == "save" ? null : ReadWorld(phase == "load" ? loaded : returning);
        using var worker = new BucketWalkBench(saved, pond: pond);
        var actor = worker.actor;
        if (phase == "save")
        {
            Require(actor.SelectedBucketDuty == BucketDuty.Fetch, "Missing empty bucket");
            worker.ReachSupply();
            Require(actor.Phase == BorrowedDutyPhase.AwaitingCredit, "Did not reach the bank");
            pond.CompleteDemand();
            pond.CompleteDemand();
            Require(actor.SelectedBucketDuty == BucketDuty.Deliver && Mathf.Approximately(pond.RemainingWater, .3f),
                "Missing paid shore bucket");
            worker.Save(loaded);
            return;
        }

        if (phase == "load")
        {
            Require(actor.SelectedBucketDuty == BucketDuty.Deliver, "Missing loaded delivery");
            actor.RequestCancel();
        }
        else Require(actor.SelectedBucketDuty == BucketDuty.ReturnWater, "Missing loaded return");
        Require(actor.Tick(.01f) == ExecutorStatus.Success && actor.SelectedBucketDuty == BucketDuty.Holding &&
            worker.TryResumeReturn() && actor.SelectedBucketDuty == BucketDuty.ReturnWater,
            "Lost held water or failed to resume return");
        worker.FinishOverflow(phase == "load" ? returning : null);
        Require(Mathf.Approximately(pond.RemainingWater, .3f), "Returning a bucket debited the pond");
    }

    private static void RecoverWithoutSpare(string returning)
    {
        using var pond = new WaterBench(.3f, 0);
        using var worker = new BucketWalkBench(ReadWorld(returning), pond: pond);
        worker.spare.OnExitFinishedState();
        Require(worker.actor.Tick(.01f) == ExecutorStatus.Success && !worker.TryResumeReturn() &&
            worker.actor.SelectedBucketDuty == BucketDuty.Holding && !worker.actor.HasReservations,
            "A retired bell accepted a return");
        worker.bell.Returns.TakeExisting(WardenEquipment.Bucket);
        Require(worker.TryResumeReturn() && worker.recovery.ReturnDestination == worker.bell.Returns,
            "Worker could not switch to newly open home rack");
        worker.FinishOverflow(null);
        Require(Mathf.Approximately(pond.RemainingWater, .3f), "Replanning debited the pond");
    }

    private void FinishOverflow(string checkpoint)
    {
        var status = ExecutorStatus.Running;
        int home = bell.Returns.AmountInStock("Water");
        for (int i = 0; i < 100 && status == ExecutorStatus.Running; i++)
        {
            Require(spare.Returns.AmountInStock("Water") == 2 && bell.Returns.AmountInStock("Water") == home &&
                actor.WaterStock == 1 && !actor.HasReservations, "Premature return or reservation");
            speed.Tick();
            rig.Walker.Tick();
            status = actor.Tick(.01f);
            rig.Mover.Tick();
            if (checkpoint != null && i == 2)
            {
                Require(!rig.Walker.Stopped(), "Expected moving return");
                Save(checkpoint);
                return;
            }
        }
        Require(checkpoint == null && status == ExecutorStatus.Success && bucket.IsEmpty && !actor.HasReservations &&
            !actor.ReturnAssigned && actor.SelectedBucketDuty == BucketDuty.None &&
            spare.Returns.AmountInStock("Water") == (spare.Finished ? 3 : 2) &&
            bell.Returns.AmountInStock("Water") == 3, "Bell failed to receive the exact paid bucket");
        Debug.Log($"BENCH unused shore bucket deposited after two reloads, spare open={spare.Finished}");
    }
}
