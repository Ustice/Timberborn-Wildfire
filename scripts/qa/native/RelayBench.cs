using Timberborn.Carrying;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Isolate the exchange from travel. Each pair is assumed to be at its
// meeting point. The water comes from the clean intake branch of WaterBench.
internal static class RelayBench
{
    private static readonly global::Timberborn.Goods.GoodAmount Unit = WardenEquipment.Bucket;

    private static int Walk(WaterCarrier worker, float goal)
    {
        int ticks = 0;
        while (!worker.At(goal))
        {
            Require(++ticks <= 50, $"Missed destination {goal} at {worker.Position}");
            worker.WalkTo(goal);
        }
        return ticks;
    }

    internal static void Run(string phase, string directory)
    {
        bool first = phase == "load";
        var input = ReadWorld(Path.Combine(directory, first ? "Bucket.json" : "middle.json"));
        var loaded = input.Entities().Where(e => e.TemplateName == "Warden").ToArray();
        Require(loaded.Length == (first ? 1 : 3), "Unexpected relay membership");
        var source = input.Entities().Single(e => e.TemplateName == "Intake");
        var resources = new NativeResourceCoordinator();
        using var a = new WaterCarrier(resources, loaded[0]);
        using var b = new WaterCarrier(resources, first ? null : loaded[1]);
        using var c = new WaterCarrier(resources, first ? null : loaded[2]);
        Require(a.Stock == (first ? 1 : 0) && b.Stock == (first ? 0 : 1) && c.Stock == 0, "Water lost in transit");
        Require(a.Speed() == 2.7f && b.Speed() == 2.7f && c.Speed() == 2.7f, "Unexpected bucket movement speed");
        var from = first ? a : b;
        var to = first ? b : c;
        int commits = 0;
        void Commit() => commits++;
        Require(!from.Equipment.TryReturn(to.Bucket, from.Reserver, Commit), "Unreserved handoff");
        from.Reserver.ReserveCapacity(to.Bucket, Unit);
        Require(!to.Bucket.HasUnreservedCapacity(Unit), "Two senders could reserve one bucket");
        Require(from.Equipment.TryReturn(to.Bucket, from.Reserver, Commit), "Pass rejected");
        Require(!from.Equipment.TryReturn(to.Bucket, from.Reserver, Commit), "Repeated pass succeeded");
        Require(commits == 1 && from.Stock == 0 && to.Stock == 1 && !from.Reserver.HasReservedCapacity &&
            to.Bucket.ReservedCapacity("Water") == 0 && !to.Hands.IsCarrying, "Pass did not balance");
        resources.ThrowIfSaveUnsafe();
        WriteWorld(Path.Combine(directory, first ? "middle.json" : "last.json"), source, a.Save(), b.Save(), c.Save());
        if (!first)
        {
            float equipped = c.Speed();
            int outTicks = Walk(c, 23);
            int emptyTicks = Walk(a, 23);
            Require(outTicks == emptyTicks, "Unexpected equipment slowdown");
            c.Bucket.TakeExisting(Unit);
            c.Hands.PutGoodsInHands(new CarriedGood(Unit, CarriedGoodType.Available));
            float carrying = c.Speed();
            int backTicks = Walk(c, 0);
            Require((emptyTicks, outTicks, backTicks) == (14, 14, 28), "Native walking time changed");
            Debug.Log($"BENCH 23 tiles empty={emptyTicks} bucket={outTicks} hands={backTicks}");
            Require(equipped == 2.7f && carrying == 1.35f && c.Stock == 0, "Native carrying control failed");
            Debug.Log($"BENCH same Water good, base speed bucket={equipped:R} hands={carrying:R}");
        }
        Debug.Log($"BENCH relay stock={a.Stock},{b.Stock},{c.Stock} hands={(c.Hands.IsCarrying ? 1 : 0)}");
    }
}
