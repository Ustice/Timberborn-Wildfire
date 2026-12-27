using Timberborn.BehaviorSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private static void ShoreInterruptions()
    {
        ResumeBeforeWorkerTick(.5f);
        ResumeBeforeWorkerTick(.2f); // The pending withdrawal drains the pond.
        RecallAtBank(RecallTiming.Live);
        RecallAtBank(RecallTiming.BeforeSave);
        RecallAtBank(RecallTiming.AfterLoad);
        DrainedPond(BankReload.None);
        DrainedPond(BankReload.WorkerFirst);
        DrainedPond(BankReload.CreditFirst);
        LostReturnTank(filled: false);
        LostReturnTank(filled: true);
        LeaveBankBeforeCredit();
        LeaveFireBeforeThrow();
        Debug.Log("BENCH displacement before intake or throw preserved the pond or a full bucket for return");
        CancelAtBank(false);
        CancelAtBank(true);
        CancelAtBank(false, BankReload.WorkerFirst);
        CancelAtBank(true, BankReload.CreditFirst);
    }

    private void RestoreAtBank(bool workerFirst)
    {
        ReloadExecutor();
        Require(actor.Rejoining && actor.PendingIntake != null && actor.ReturnAssigned,
            "Lost pending shore pickup on load");
        if (workerFirst) Fetch();
    }

    private static void ResumeBeforeWorkerTick(float depth)
    {
        using var pond = new WaterBench(depth, 0);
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
            Mathf.Approximately(pond.RemainingWater, depth - .2f), "Credit failed to resume the saved pickup");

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
            !runner.TryPrepareWaterApplication(out _, out _) && Mathf.Approximately(pond.RemainingWater, depth - .2f) &&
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

    private void ExpectEmptyReturn(Vector3 origin, string reason)
    {
        Require(actor.Phase == BorrowedDutyPhase.Returning && actor.WaterAbortReason == reason &&
            !actor.ReturnAssigned && bucket.IsEmpty && !actor.HasReservations,
            $"Expected {reason} retreat, got {actor.Phase} {actor.WaterAbortReason}");
        Require(FinishReturnWalk() == ExecutorStatus.Success && actor.Phase == BorrowedDutyPhase.Idle &&
            field.AtSafeEndpoint(host.transform.position, origin), "Released duty away from the workplace");
    }

    private enum RecallTiming { Live, BeforeSave, AfterLoad }

    private static void RecallAtBank(RecallTiming timing)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var origin = worker.host.transform.position;
        worker.ReachSupply();
        if (timing == RecallTiming.AfterLoad) worker.ReloadExecutor();
        worker.site.GetComponent<FireBrigadeWorkplace>().SetVolunteers(false);
        var runner = worker.actor;
        Require(runner.CancellationRequested && runner.Phase == BorrowedDutyPhase.AwaitingCredit,
            "Workplace did not recall an empty bucket at the bank");
        if (timing == RecallTiming.BeforeSave) worker.ReloadExecutor();
        pond.CompleteDemand();
        if (timing != RecallTiming.Live)
        {
            Require(runner.Rejoining && runner.PendingPickup is null, "Recall lost the bell or kept a pickup");
            worker.ReloadExecutor(); // Save again before the worker has moved.
            Require(runner.Rejoining && runner.PendingPickup is null, "Second load changed the recall");
        }
        Require(runner.Tick(.01f) == ExecutorStatus.Running,
            $"Released a recalled volunteer at the bank, timing={timing}");
        worker.CheckAssignment(BucketDuty.Return);
        worker.ExpectEmptyReturn(origin, "actor_ineligible");
        worker.CheckAssignment(BucketDuty.None);
        Require(Mathf.Approximately(pond.RemainingWater, .5f) && worker.tank.AmountInStock("Water") == 16,
            "Recalled worker took water");
    }

    private static void DrainedPond(BankReload reload)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var origin = worker.host.transform.position;
        worker.ReachSupply();
        pond.DrainPond();
        if (reload != BankReload.None) worker.RestoreAtBank(reload == BankReload.WorkerFirst);
        pond.CompleteDemand();
        worker.ExpectEmptyReturn(origin, "source_depleted");
        Require(pond.RemainingWater == 0 && worker.tank.AmountInStock("Water") == 16, "Unexpected draw on dry shore");
    }

    private static void LostReturnTank(bool filled)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(backup: true, pond: pond);
        var origin = worker.host.transform.position;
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
            worker.ExpectEmptyReturn(origin, "return_unavailable");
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
}
