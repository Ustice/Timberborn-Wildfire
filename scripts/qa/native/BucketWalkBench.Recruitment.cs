using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private static void Recruitment()
    {
        using var tank = new BucketWalkBench(backup: true, competing: 1);
        tank.ReachSupply();
        Require(tank.actor.SelectedBucketDuty == BucketDuty.Deliver && tank.tank.AmountInStock("Water") == 29,
            "Wrong tank debit after the next workplace answered");
        tank.Walk(1);
        CheckBank(.9f, 3);
        CheckBank(.3f, 1);
    }

    private static void CheckBank(float depth, int calls)
    {
        using var pond = new WaterBench(depth, 0);
        using var shore = new BucketWalkBench(pond: pond, competing: calls);
        shore.ReachSupply();
        pond.CompleteDemand();
        pond.CompleteDemand();
        Require(shore.actor.SelectedBucketDuty == BucketDuty.Deliver && Mathf.Approximately(pond.RemainingWater, depth - .2f),
            "Wrong shore debit after the next workplace answered");
        shore.Walk(1);
    }

    // Every earlier workplace has a worker on a native walking job. The
    // next one could accept a bucket on any of the following surveys.
    private void DispatchPastBusyShops(Workplace ready, INavigationService navigation, int calls)
    {
        var crews = bell.Mobilization;
        var original = ready.GetComponent<FireBrigadeWorkplace>();
        original.OnExitFinishedState();
        var busy = new List<BorrowedDutyExecutor>();
        var objects = new List<GameObject>();
        Worker Working(Workplace workplace)
        {
            var resident = new GameObject("Busy employee");
            objects.Add(resident);
            var (runner, _, _, _) = StaffRunner(resident, Entity(null), Empty<Inventory>(), workplace, navigation);
            busy.Add(runner);
            Set(runner.GetComponent<BehaviorManager>(), "_runningExecutor", runner.GetComponent<WalkToPositionExecutor>());
            if (workplace == ready) resident.transform.position += Vector3.right;
            return runner.GetComponent<Worker>();
        }
        const int shops = 5;
        try
        {
            for (int i = 0; i < shops - 1; i++)
            {
                var shop = new GameObject("Busy workshop");
                objects.Add(shop);
                var district = Empty<DistrictBuilding>();
                var jobs = Empty<Workplace>();
                var donor = new FireBrigadeWorkplace(crews.Roster);
                BindWithLookups(shop, new[] { typeof(WardenStation) }, Entity(null),
                    new TemplateSpec { TemplateName = "Workshop.Folktails" }, jobs, Empty<PausableBuilding>(), district, donor);
                Set(district, "<District>k__BackingField", ready.GetComponent<DistrictBuilding>().District);
                donor.Awake();
                donor.SetVolunteers(true);
                donor.OnEnterFinishedState();
                jobs.EnableComponent();
                Set(jobs, "_assignedWorkers", new List<Worker> { Working(jobs) });
            }
            if (tank != null)
                Set(ready, "_assignedWorkers", new List<Worker> { Working(ready), actor.GetComponent<Worker>() });
            original.OnEnterFinishedState();
            bell.AllowTankWater = tank != null;
            void Survey(long revision)
            {
                Set(resources, "<FieldRevision>k__BackingField", revision);
                Set(crews, "_nextRefresh", 0f);
                crews.UpdateSingleton();
                var report = crews.Observe(bell);
                Debug.Log($"BENCH rotation revision={revision} tank={tank != null} staffed={bell.Staffing.Staffed} pending={report.Pending} ready={crews.IsArmedAt(ready)}");
                Require(bell.Staffing.Staffed == shops && report.Pending == calls &&
                    report.Standby != BellStandby.Error, "Unexpected available water or crew limit");
            }
            Survey(1);
            Require(!crews.IsArmedAt(ready), "Expected busy workplaces first");
            Survey(1);
            Require(!crews.IsArmedAt(ready), "Rotated calls while paused");
            for (int i = 2; i <= shops && !crews.IsArmedAt(ready); i++) Survey(i);
            Require(crews.IsArmedAt(ready), "Busy workplaces monopolized every bucket call");
            if (tank != null)
            {
                // This call was surveyed for the busy colleague a tile away.
                // The next time around the ready employee needs a fresh route.
                Require(!crews.TryOffer(ready, actor) && tank.AmountInStock("Water") == 30, "Inherited an unsurveyed tank trip");
                for (int i = shops + 1; i <= shops * 2; i++) Survey(i);
            }
            Require(crews.TryOffer(ready, actor), "Never surveyed the ready employee's departure");
            Require(!actor.HasReservations && bucket.IsEmpty && crews.Observe(bell).Pending == calls - 1,
                "Calling the next workplace changed water or exceeded the limit");
            foreach (var runner in busy)
                Require(!runner.ReturnAssigned && runner.GetComponent<BehaviorManager>().IsRunningExecutor<WalkToPositionExecutor>(),
                    "Interrupted a native job to answer the bell");
        }
        finally
        {
            foreach (var runner in busy) runner.DeleteEntity();
            Set(ready, "_assignedWorkers", new List<Worker> { actor.GetComponent<Worker>() });
            foreach (var item in objects) UnityEngine.Object.DestroyImmediate(item);
        }
    }
}
