using Timberborn.BehaviorSystem;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private static void CheckPointTrial()
    {
        using var lane = new BucketWalkBench();
        lane.actor.RequestCancel();
        lane.ExpectReturn("actor_ineligible");
        var donor = lane.actor.GetComponent<Worker>().Workplace;
        var volunteer = new GameObject("Trial volunteer");
        var cargo = Empty<Inventory>();
        var (runner, _, walk, pace) = lane.StaffRunner(volunteer, Entity(null), cargo, donor, new FlatNavigation());
        var trial = new BorrowedDutyFixture(lane.resources);
        Set(trial, "<AdmissionsEnabled>k__BackingField", true);
        var offers = new BrigadeOfferProvider(lane.bell.Mobilization, trial).Get();
        var manager = runner.GetComponent<BehaviorManager>();
        var origin = volunteer.transform.position;
        var point = origin + Vector3.right * 3;
        try
        {
            Visit(endShift: false);
            Visit(endShift: true);
        }
        finally
        {
            runner.DeleteEntity();
            UnityEngine.Object.DestroyImmediate(volunteer);
        }

        ExecutorStatus Step()
        {
            pace.Tick();
            walk.Walker.Tick();
            var status = runner.Tick(.01f);
            walk.Mover.Tick();
            return status;
        }

        void Visit(bool endShift)
        {
            trial.Arm(donor, point);
            Require(offers.TryOffer(donor, runner) && !offers.IsArmedAt(donor), "Point trial did not claim its offer");
            Set(manager, "_runningExecutor", runner);
            Require(Step() == ExecutorStatus.Running && runner.Phase == BorrowedDutyPhase.Outbound &&
                volunteer.transform.position.x > origin.x && volunteer.transform.position.x < point.x,
                "Expected a moving volunteer before shift change");
            if (endShift) EndKeeperShift(runner.GetComponent<WorkerWorkingHours>());
            else
            {
                for (int i = 0; i < 60 && runner.Phase == BorrowedDutyPhase.Outbound; i++) Step();
                Require(runner.Phase == BorrowedDutyPhase.AtPoint && lane.field.AtSafeEndpoint(volunteer.transform.position, point),
                    "Volunteer missed the trial destination");
            }
            Require(Step() == ExecutorStatus.Running && runner.Phase == BorrowedDutyPhase.Returning,
                "Expected the volunteer to turn back");
            var result = ExecutorStatus.Running;
            for (int i = 0; i < 60 && result == ExecutorStatus.Running; i++) result = Step();

            // A shift change can stop the empty walker short of the tile center.
            var home = endShift
                ? Vector3Int.FloorToInt(volunteer.transform.position) == Vector3Int.FloorToInt(origin)
                : lane.field.AtSafeEndpoint(volunteer.transform.position, origin);
            Require(home && walk.Walker.Stopped() && result == ExecutorStatus.Success && runner.Phase == BorrowedDutyPhase.Idle,
                $"Trial walk did not release the volunteer at home. Shift ended={endShift}");
            Require(cargo.IsEmpty && !runner.ReturnAssigned && lane.actor.RetainedWater,
                "Point trial changed a bucket or its return assignment");
            Set(manager, "_runningExecutor", null);
        }
    }
}
