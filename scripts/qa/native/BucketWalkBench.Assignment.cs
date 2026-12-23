using Timberborn.BehaviorSystem;
using Timberborn.GameDistricts;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    // The bell still authorizes the trip. Only the worker's circumstances change.
    private static void InterruptedThrows()
    {
        CheckInterruption("shift ended", runner => EndKeeperShift(runner.actor.GetComponent<WorkerWorkingHours>()));
        CheckInterruption("work refused", runner =>
            Set(runner.actor.GetComponent<WorkRefuser>(), "<RefusesWork>k__BackingField", true));
        CheckInterruption("employer changed", runner =>
            Set(runner.actor.GetComponent<Worker>(), "<Workplace>k__BackingField", runner.bell.Workplace));
        var other = new UnityEngine.GameObject("New district");
        try
        {
            var district = Empty<DistrictCenter>();
            Bind(other, district);
            CheckInterruption("district changed", runner =>
                Set(runner.actor.GetComponent<Citizen>(), "<AssignedDistrict>k__BackingField", district));
        }
        finally { UnityEngine.Object.DestroyImmediate(other); }
    }

    private static void CheckInterruption(string reason, Action<BucketWalkBench> interrupt)
    {
        using var runner = new BucketWalkBench();
        runner.ReachFire(3);
        var actor = runner.actor;
        var destination = runner.recovery.ReturnDestination;
        Require(actor.TryPrepareWaterApplication(out _, out var commit), $"Missing throw before {reason}");
        interrupt(runner);
        Require(!actor.TryPrepareWaterApplication(out _, out _), $"Offered a new throw after {reason}");
        bool rejected = false;
        try { commit(); }
        catch (InvalidOperationException error) when (error.Message.Contains("lost its current ready owner"))
        {
            rejected = true;
        }
        Require(rejected && actor.AppliedAt is null, $"Committed a stale throw after {reason}");
        Require(actor.Tick(.01f) == ExecutorStatus.Success && actor.Phase == BorrowedDutyPhase.Idle &&
            actor.WaterAbortReason == "actor_ineligible" && actor.RetainedWater && runner.recovery.RecoveryReady &&
            ReferenceEquals(runner.recovery.ReturnDestination, destination) && runner.bucket.AmountInStock("Water") == 1,
            $"Lost bucket or return assignment after {reason}");
    }
}
