using Timberborn.BehaviorSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class BucketWalkBench
{
    private static void BlockedDelivery(bool stillBurning)
    {
        using var pond = new WaterBench(.5f, 0);
        using var worker = new BucketWalkBench(pond: pond);
        worker.ReachSupply();
        pond.CompleteDemand();
        pond.CompleteDemand();
        var runner = worker.actor;
        Require(runner.SelectedBucketDuty == BucketDuty.Deliver, "No paid bucket to turn back");
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Wildfire.Brigade.Deliver"] = "Delivering",
            ["Wildfire.Brigade.Holding"] = "Holding",
            ["Wildfire.Brigade.ReturnWater"] = "Returning",
            ["Wildfire.Brigade.Blocked.Smoke"] = "Blocked by smoke"
        });
        var panel = new BrigadeDutyFragment(loc, new BrigadeMarkers(null, null), NativeBench.Tips(loc));
        var root = panel.InitializeFragment();
        panel.ShowFragment(runner);
        var reason = root.Q<Label>("WildfireBlockedThrow");
        Require(reason.style.display == DisplayStyle.None, "Explained a delivery still in progress");

        // Close every throwing position at head height after the pickup.
        for (int x = 2; x <= 6; x++)
        for (int y = 2; y <= 6; y++)
            worker.board.Air[ResponseBoard.Grid.ToIndex(x, y, 2)] = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
        if (!stillBurning) worker.board.Cells[worker.fire] = 0;
        Require(runner.Tick(.01f) == ExecutorStatus.Success && runner.SelectedBucketDuty == BucketDuty.Holding,
            "Failed to keep the unused bucket");
        panel.UpdateFragment();
        if (!stillBurning)
        {
            Require(runner.Turnback is null && reason.style.display == DisplayStyle.None, "Blamed smoke for a spent target");
            panel.ClearFragment();
            return;
        }
        Require(runner.Turnback?.Cause == RouteHazard.Smoke && reason.style.display == DisplayStyle.Flex &&
            reason.text == "Blocked by smoke", "Missing bucket explanation");
        Array.Clear(worker.board.Air, 0, worker.board.Air.Length);
        Require(worker.TryResumeReturn(), "No return after smoke cleared");
        var report = worker.bell.Mobilization.Observe(worker.bell);
        Require(report.Turnback is { Cause: RouteHazard.Smoke } cause && cause.Spot.Inspect(worker.field) is null,
            "Bell lost the reason or still located cleared smoke");
        panel.UpdateFragment();
        Require(root.Q<Label>("WildfireBrigadeDuty").text == "Returning" && reason.style.display == DisplayStyle.Flex,
            "Missing return explanation");
        worker.FinishOverflow(null);
        panel.UpdateFragment();
        Require(runner.Turnback is null && reason.style.display == DisplayStyle.None, "Stale turnback after deposit");
        panel.ClearFragment();
        UnityEngine.Debug.Log("BENCH blocked shore throw retained its explanation until deposit and released the cleared location");
    }
}
