using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Metrics;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Observe the worker's real selection loop with controlled responses. No
// mobilization, movement or delivery is inferred from accepting an offer.
internal static class WorkBench
{
    private sealed class Offer(string name, List<string> calls) : WorkplaceBehavior
    {
        internal bool Accept = true;
        public override Decision Decide(BehaviorAgent agent)
        {
            calls.Add(name);
            return Accept ? Decision.ReleaseNextTick() : Decision.ReleaseNow();
        }
    }

    internal static void Run()
    {
        var host = new GameObject("Workplace");
        try
        {
            var calls = new List<string>();
            var plants = new Offer("plants", calls);
            var idle = Empty<WaitInsideIdlyWorkplaceBehavior>();
            var field = new Offer("field", calls);
            var workplace = Empty<Workplace>();
            Set(workplace, "_workplaceBehaviors", new List<WorkplaceBehavior>());
            var agent = Empty<BehaviorAgent>();
            var executor = Empty<BorrowedDutyExecutor>();
            var duty = Empty<BorrowedDutyBehavior>();
            Bind(host, agent, executor, duty);

            bool armed = false, accept = false;
            var bell = new BorrowedDutyWorkplaceBehavior(new BrigadeOffers(
                donor => armed && ReferenceEquals(donor, workplace),
                (donor, actor) =>
                {
                    Require(ReferenceEquals(donor, workplace) && ReferenceEquals(actor, executor), "Wrong donor or worker");
                    calls.Add("bell");
                    if (!armed || !accept) return false;
                    armed = false;
                    return true;
                }));
            var pause = Empty<PausableBuilding>();
            Bind(host, workplace, plants, bell, field, idle, pause);
            bell.Awake();
            CheckPause(workplace, pause);
            var decide = NativeSelection(workplace, agent);
            var jobs = TimberbornWorkplaceList.Mutable(workplace);
            var tail = new Offer("after idle", calls);
            jobs.Add(tail);

            void Check(params string[] expected)
            {
                calls.Clear();
                var decision = decide();
                Require(calls.SequenceEqual(expected), "Wrong offer order: " + string.Join(",", calls));
                var winner = expected.Last();
                if (winner == "bell")
                {
                    Require(ReferenceEquals(decision.Behavior, duty) && ReferenceEquals(decision.Executor, executor),
                        "The workplace kept the trip instead of transferring it to the volunteer");
                    return;
                }
                Require(ReferenceEquals(decision.Behavior, winner == "plants" ? plants : field),
                    "The worker failed to take the accepted routine job: " + winner);
            }

            Check("plants");
            WorkplaceJobOrder.PlaceFertilizer(workplace, field);
            Check("field");
            armed = true;
            bell.Update();
            WorkplaceJobOrder.PlaceFertilizer(workplace, field);
            Check("bell", "field");

            // Change the selected good during an alarm. A refusal must still
            // reach plants or loose ash in this very same native decision.
            WorkplaceJobOrder.PlaceAsh(workplace, field, GatheringPriority.PlantsFirst);
            Check("bell", "plants");
            plants.Accept = false;
            Check("bell", "plants", "field");
            plants.Accept = true;
            WorkplaceJobOrder.PlaceAsh(workplace, field, GatheringPriority.ContaminatedAsh);
            Check("bell", "field");
            field.Accept = false;
            Check("bell", "field", "plants");
            field.Accept = true;

            accept = true;
            Check("bell");
            Require(jobs.SequenceEqual(new WorkplaceBehavior[] { field, plants, bell, idle, tail }),
                "An accepted trip left the wrong priority for the next worker");
            Check("field");
            field.Accept = false;
            Check("field", "plants");
            field.Accept = true;

            armed = true;
            bell.Update();
            WorkplaceJobOrder.PlaceAsh(workplace, field, GatheringPriority.PlantsFirst);
            armed = false;
            bell.Update();
            Check("plants");
            plants.Accept = false;
            Check("plants", "bell", "field");
            Require(jobs.SequenceEqual(new WorkplaceBehavior[] { plants, bell, field, idle, tail }),
                "Cancellation lost the selected plant priority or the native idle cutoff");
            plants.Accept = true;
            WorkplaceJobOrder.PlaceAsh(workplace, field, GatheringPriority.FertileAsh);
            Check("field");
            CheckGathererEntry(workplace, field, idle);
            CheckReordering(workplace, bell, field, idle);
            Debug.Log("BENCH native worker accepted bell, fell through on refusal and restored normal order");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void CheckPause(Workplace workplace, PausableBuilding pause)
    {
        workplace.EnableComponent();
        Require(ResponseWorkplace.Available(workplace), "Open workplace rejected");
        Set(pause, "<Paused>k__BackingField", true);
        Require(workplace.Enabled && !ResponseWorkplace.Available(workplace), "Paused workplace accepted");
        Set(pause, "<Paused>k__BackingField", false);
        Require(ResponseWorkplace.Available(workplace), "Reopened workplace rejected");
        Debug.Log("BENCH paused workplace excluded while Enabled remained true");
    }

    private static Func<Decision> NativeSelection(Workplace workplace, BehaviorAgent agent)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(Workplace).GetMethod("ValidateWorkplaceBehaviors", flags).Invoke(workplace, null);
        var worker = Empty<Worker>();
        Set(worker, "<Workplace>k__BackingField", workplace);
        var root = Empty<WorkerRootBehavior>();
        Set(root, "_worker", worker);
        Set(root, "_behaviorAgent", agent);
        Set(root, "_metricsService", FormatterServices.GetUninitializedObject(typeof(IMetricsService).Assembly.GetType("Timberborn.Metrics.MetricsService", true)));
        var select = typeof(WorkerRootBehavior).GetMethod("WorkAtWorkplace", flags);
        return () => (Decision)select.Invoke(root, null);
    }

    private static void CheckGathererEntry(Workplace workplace, WorkplaceBehavior field, WorkplaceBehavior idle)
    {
        var jobs = TimberbornWorkplaceList.Mutable(workplace);
        var entry = Empty<GathererEntry>();
        jobs.Add(entry);
        WorkplaceJobOrder.PlaceEntry(workplace, entry);
        WorkplaceJobOrder.PlaceAsh(workplace, field, GatheringPriority.PlantsFirst);
        Require(WorkplaceJobOrder.BeforeIdle(workplace, entry), "Ash displaced the idle guard");
        jobs.Insert(jobs.IndexOf(idle), new Offer("other", new()));
        Require(!WorkplaceJobOrder.BeforeIdle(workplace, entry), "Guard would block another job");
        jobs.Remove(idle);
        Require(!WorkplaceJobOrder.BeforeIdle(workplace, entry), "Guard claimed a missing idle walk");
    }

    private static void CheckReordering(Workplace workplace, WorkplaceBehavior bell, WorkplaceBehavior field, WorkplaceBehavior idle)
    {
        var jobs = TimberbornWorkplaceList.Mutable(workplace);
        var order = new BorrowedDutyWorkplaceOrder();
        var other = new Offer("other", new());
        jobs.Clear();
        jobs.AddRange(new[] { field, bell, idle });

        order.Promote(workplace, bell);
        jobs.Insert(2, other);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, other, bell, idle }), "Bell should return immediately before idle");

        order.Promote(workplace, bell);
        jobs.Remove(idle);
        var tail = new Offer("tail", new());
        jobs.Add(tail);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, other, bell, tail }), "Did not return behind the previous job");

        order.Promote(workplace, bell);
        jobs.Remove(other);
        jobs.Remove(tail);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, bell }), "Did not append when both neighbors disappeared");

        order.Promote(workplace, bell);
        jobs.Remove(bell);
        order.Restore();
        Require(!jobs.Contains(bell), "Restoring priority re-registered a removed offer");
    }
}
