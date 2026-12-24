using Timberborn.BehaviorSystem;
using Timberborn.Characters;
using Timberborn.MortalSystem;
using Timberborn.NeedSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Contact and presentation use the same native owner, even without a camera.
internal static class GearBench
{
    internal static void Run()
    {
        var host = new GameObject("Warden gear");
        try
        {
            var resources = new NativeResourceCoordinator();
            var warden = new WardenExecutor(null, null, resources, null, null);
            var duty = new BorrowedDutyExecutor(null, resources, null, null, new FireBellRoster());
            var recovery = new BorrowedDutyBehavior(resources, null, null);
            var manager = Empty<BehaviorManager>();
            var body = Empty<Character>();
            var mortal = Empty<Mortal>();
            var needs = Empty<NeedManager>();
            Bind(host, warden, duty, recovery, body, mortal, manager, needs);
            Set(body, "<Alive>k__BackingField", true);
            Set(mortal, "_character", body);
            Set(warden, "_behaviorManager", manager);
            Set(warden, "_mortal", mortal);
            Set(warden, "_returnBehavior", recovery);
            Set(duty, "_manager", manager);
            Set(duty, "_returnBehavior", recovery);
            Set(recovery, "_executor", duty);
            var trip = new WardenSortie();
            Set(warden, "_sortie", trip);
            bool Protected() => needs.TryGetComponent(out WardenExecutor actor) && actor.WearingGear;
            Set(manager, "_runningExecutor", warden);
            Require(!Protected(), "Idle Warden protected");
            foreach (WardenPhase phase in Enum.GetValues(typeof(WardenPhase)))
            {
                if (phase == WardenPhase.Idle) continue;
                trip.Restore((int)phase, 0);
                Require(Protected(), $"No gear during {phase}");
            }
            Set(manager, "_runningExecutor", duty);
            Require(!Protected(), "Stale phase protected a volunteer");
            duty.RestoreDuty((int)BorrowedDutyPhase.Returning, 0, false, waterSortie: false, returnOnly: true);
            recovery.RestoreReturn(null, wardenTank: false);
            Require(!Protected(), "Bucket return used Warden gear");
            recovery.RestoreReturn(null, wardenTank: true);
            Require(Protected(), "Tank return lost gear");
            Set(manager, "_runningExecutor", null);
            Require(!Protected(), "Retained cargo kept gear");
            Set(manager, "_runningExecutor", warden);
            Set(body, "<Alive>k__BackingField", false);
            Require(!Protected(), "Dead Warden kept gear");
            Debug.Log("BENCH gear tracked active response and tank recovery only");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
}
