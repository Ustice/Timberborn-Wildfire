using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Wildfire.Timberborn.FireResponse;
using Timberborn.Metrics;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Observe the worker's real selection loop with controlled responses. No
// mobilization, movement or delivery is inferred from accepting an offer.
internal static class WorkBench
{
    private sealed class Offer(string name, List<string> calls) : WorkplaceBehavior
    {
        internal bool Accept = true;
        internal Action Accepted;
        public override Decision Decide(BehaviorAgent agent)
        {
            calls.Add(name);
            if (!Accept) return Decision.ReleaseNow();
            Accepted?.Invoke();
            return Decision.ReleaseNextTick();
        }
    }

    internal static void Run()
    {
        var host = new GameObject("Workplace");
        try
        {
            var calls = new List<string>();
            var idle = new Offer("idle", calls);
            var bell = new Offer("bell", calls);
            var field = new Offer("field", calls);
            var workplace = Empty<Workplace>();
            Set(workplace, "_workplaceBehaviors", new List<WorkplaceBehavior>());
            var order = new BorrowedDutyWorkplaceOrder();
            var pause = Empty<PausableBuilding>();
            Bind(host, workplace, idle, bell, field, pause);
            workplace.EnableComponent();
            Require(ResponseWorkplace.Available(workplace), "Open workplace rejected");
            Set(pause, "<Paused>k__BackingField", true);
            Require(workplace.Enabled && !ResponseWorkplace.Available(workplace), "Paused workplace accepted");
            Set(pause, "<Paused>k__BackingField", false);
            Require(ResponseWorkplace.Available(workplace), "Reopened workplace rejected");
            Debug.Log("BENCH paused workplace excluded while Enabled remained true");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(Workplace).GetMethod("ValidateWorkplaceBehaviors", flags).Invoke(workplace, null);
            var worker = Empty<Worker>();
            Set(worker, "<Workplace>k__BackingField", workplace);
            var root = Empty<WorkerRootBehavior>();
            Set(root, "_worker", worker);
            Set(root, "_metricsService", FormatterServices.GetUninitializedObject(typeof(IMetricsService).Assembly.GetType("Timberborn.Metrics.MetricsService", true)));
            var select = typeof(WorkerRootBehavior).GetMethod("WorkAtWorkplace", flags);
            void Check(params string[] expected)
            {
                calls.Clear();
                select.Invoke(root, null);
                Require(calls.SequenceEqual(expected), "Wrong offer order: " + string.Join(",", calls));
            }
            Check("idle");
            TimberbornWorkplaceBehaviors.PlaceRoutine(workplace, field, RoutinePosition.First);
            Check("field");
            order.Update(workplace, bell, true);
            bell.Accept = false;
            Check("bell", "field");
            bell.Accept = true;
            bell.Accepted = order.Restore;
            Check("bell");
            Check("field");
            field.Accept = false;
            Check("field", "idle");
            // A plant priority gives native gathering first refusal. If both
            // native offers decline, the flag can still pick up loose ash.
            field.Accept = true;
            bell.Accept = false;
            TimberbornWorkplaceBehaviors.PlaceRoutine(workplace, field, RoutinePosition.BeforeIdle);
            Check("idle");
            idle.Accept = false;
            Check("idle", "bell", "field");
            TimberbornWorkplaceBehaviors.PlaceRoutine(workplace, field, RoutinePosition.First);
            Check("field");
            CheckReordering(workplace, bell, field, idle);
            Debug.Log("BENCH native worker accepted bell, fell through on refusal and restored normal order");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void CheckReordering(Workplace workplace, Offer bell, Offer field, Offer idle)
    {
        var jobs = TimberbornWorkplaceList.Mutable(workplace);
        var order = new BorrowedDutyWorkplaceOrder();
        var other = new Offer("other", new());
        jobs.Clear();
        jobs.AddRange(new[] { field, bell, idle });

        order.Update(workplace, bell, true);
        jobs.Insert(2, other);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, other, bell, idle }), "Bell should return immediately before idle");

        order.Update(workplace, bell, true);
        jobs.Remove(idle);
        var tail = new Offer("tail", new());
        jobs.Add(tail);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, other, bell, tail }), "Did not return behind the previous job");

        order.Update(workplace, bell, true);
        jobs.Remove(other);
        jobs.Remove(tail);
        order.Restore();
        Require(jobs.SequenceEqual(new[] { field, bell }), "Did not append when both neighbors disappeared");

        order.Update(workplace, bell, true);
        jobs.Remove(bell);
        order.Restore();
        Require(!jobs.Contains(bell), "Restoring priority re-registered a removed offer");
    }
}
