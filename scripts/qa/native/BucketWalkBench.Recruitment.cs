using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Wildfire.Core;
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
        // One shore pickup leaves four workplaces without a bank.
        // Tank backup must wait while that single shore call is pending.
        CheckBank(.3f, 1, backup: true);
        SmokeCrossing(false);
        SmokeCrossing(true);
    }

    private static void SmokeCrossing(bool cliff)
    {
        var road = Enumerable.Range(0, 7).Select(y => new Vector3(4.5f, 1, y + .5f));
        var bypass = Enumerable.Range(1, 5).Select(y => new Vector3(2.5f, 1, y + .5f));
        var graph = new TerrainRoutes(new(9, 9, 5));
        var path = graph.Connect(road.Concat(bypass).Append(new(3.5f, 1, 1.5f)).Append(new(3.5f, 1, 5.5f)));
        using var crew = new BucketWalkBench(lane: new Lane(path, 8, cliff: cliff), backup: true);
        crew.ReachSupply();
        Require(crew.actor.SelectedBucketDuty == BucketDuty.Deliver && crew.tank.AmountInStock("Water") == 29,
            "Missing the paid bucket at the fifth tank");
        crew.Walk(1);
    }

    private void DispatchBeyondSmoke(Workplace workplace, DistrictCenter district, DistrictInventoryRegistry stores, bool cliff)
    {
        if (cliff) board.LightHighShelf(eastbound: false);
        var crews = bell.Mobilization;
        bell.AllowTankWater = true;
        board.Air[ResponseBoard.Grid.ToIndex(4, 3, 2)] = new WildfireTransportFieldState(0, 1, 1, 0, 0, false).Pack();
        // Two tanks before the smoke and two beyond. Each has water
        // but only the farther side road connects two safe walks.
        foreach (var y in new[] { 1, 2, 4, 5 })
        {
            var extra = new GameObject("Tank on smoky road");
            extra.transform.SetParent(tankHost.transform);
            var store = WaterTank(extra, district, new Vector3(4.5f, 1, y + .5f));
            store.GiveExisting(new GoodAmount("Water", 30));
            stores.Add(store);
        }

        bool Survey(long revision)
        {
            Set(resources, "<FieldRevision>k__BackingField", revision);
            Set(crews, "_nextRefresh", 0f);
            crews.UpdateSingleton();
            var report = crews.Observe(bell);
            Debug.Log($"BENCH extra tank revision={revision} calls={report.Pending} status={report.Standby}");
            int full = 0;
            foreach (var store in stores.ActiveInventoriesWithStock("Water"))
                if (store.UnreservedAmountInStock("Water") == 30) full++;
            Require(report.Standby != BellStandby.Error && !actor.HasReservations && bucket.IsEmpty && full == 5,
                "Preview reserved stock or failed to survey");
            return crews.IsArmedAt(workplace);
        }

        Require(!Survey(1) && !Survey(1), "Paused search spent another preview");
        // The near shelf consumes the first survey. The distant smoke
        // crossing must retain its bank search across the next near survey.
        if (cliff) Require(!Survey(2) && !Survey(3), "Crew skipped a blocked route");
        long next = cliff ? 4 : 2;
        Require(Survey(next) && Survey(next) && crews.TryOffer(workplace, actor) && actor.PendingTank == tank,
            "The Fire Bell did not send help via the tank on the side road");
    }

    private static void CheckBank(float depth, int calls, bool backup = false)
    {
        using var pond = new WaterBench(depth, 0);
        using var shore = new BucketWalkBench(pond: pond, competing: calls, backup: backup);
        Require(shore.actor.PendingTank == null, "A shore volunteer was sent to the tank");
        var bank = shore.bell.Mobilization.SurveyBank(shore.bell);
        Require(bank?.Pickup.HasValue == (depth >= .2f * (calls + 1)),
            "Shore survey lost track of pending calls after one volunteer accepted");
        shore.ReachSupply();
        pond.CompleteDemand();
        pond.CompleteDemand();
        Require(shore.actor.SelectedBucketDuty == BucketDuty.Deliver && Mathf.Approximately(pond.RemainingWater, depth - .2f),
            "Wrong shore debit after the next workplace answered");
        if (backup) Require(shore.tank.UnreservedAmountInStock("Water") == 30,
            "Shore pickup consumed or reserved drinking water");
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
        var workplaces = new List<Workplace>();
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
                workplaces.Add(jobs);
                Set(jobs, "_assignedWorkers", new List<Worker> { Working(jobs) });
            }
            if (dryShore != null)
                Set(ready, "_assignedWorkers", new List<Worker> { Working(ready), actor.GetComponent<Worker>() });
            original.OnEnterFinishedState();
            workplaces.Add(ready);
            bell.AllowTankWater = tank != null;
            long step = 0;
            Workplace[] Survey()
            {
                Set(resources, "<FieldRevision>k__BackingField", step);
                Set(crews, "_nextRefresh", 0f);
                crews.UpdateSingleton();
                var report = crews.Observe(bell);
                var armed = workplaces.Where(crews.IsArmedAt).ToArray();
                Require(bell.Staffing.Staffed == shops && report.Pending == calls && armed.Length == calls &&
                    report.Standby != BellStandby.Error, "Unexpected available water or crew limit");
                return armed;
            }

            Workplace[] previous = Array.Empty<Workplace>();
            void WaitForCall()
            {
                for (int i = 0; i < shops; i++)
                {
                    step++;
                    var armed = Survey();
                    Require(armed.SequenceEqual(Survey()), "Rotated calls while paused");
                    if (step == 1) Require(!crews.IsArmedAt(ready), "Expected busy workplaces first");
                    else Require(armed.Except(previous).Count() == 1, "Expected one fresh call per survey");
                    previous = armed;
                    if (crews.IsArmedAt(ready)) return;
                }
                throw new InvalidDataException("Busy workplaces monopolized every bucket call");
            }

            WaitForCall();
            if (dryShore != null)
            {
                // Only the first employee's position has been checked for a
                // tank trip. The second employee needs a fresh survey.
                Require(!crews.TryOffer(ready, actor) && tank.AmountInStock("Water") == 30, "Inherited an unsurveyed tank trip");
                WaitForCall();
            }
            // A player can change consent after a survey but before the next
            // native decision. The other workplaces keep their own calls.
            original.SetVolunteers(false);
            Require(!crews.IsArmedAt(ready) && !crews.TryOffer(ready, actor) &&
                !actor.HasReservations && !actor.ReturnAssigned && bucket.IsEmpty &&
                workplaces.Count(crews.IsArmedAt) == calls - 1,
                "A pending call ignored a change in workplace permission");
            original.SetVolunteers(true);
            Require(crews.TryOffer(ready, actor), "Never surveyed the ready employee's departure");
            Debug.Log($"BENCH rotation tank={tank != null} staffed={shops} calls={calls} answered={step}");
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
