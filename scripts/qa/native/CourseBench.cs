using Timberborn.Carrying;
using Timberborn.Goods;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;
using static Wildfire.Research.BrigadeBench;

namespace Wildfire.Research;

// Dry, unit-cost paths. Each tick buys one walk, pickup, drop, wait or
// exchange per worker. Everyone starts at the tank, including the relay.
internal sealed class CourseBench : IDisposable
{
    private readonly Store tank = new("Supply"), outlet = new("Receiver");
    private readonly NativeResourceCoordinator resources = new();
    private readonly WaterCarrier[] crew;
    private readonly bool hands, relay;
    private readonly int length, leg, exchange;
    private readonly int[] progress = new int[2];
    private readonly char[] action = new char[3];
    private static readonly GoodAmount Unit = WardenEquipment.Bucket;

    private CourseBench(int length, bool hands, int exchange)
    {
        this.length = length;
        this.hands = hands;
        this.exchange = exchange;
        relay = exchange > 0;
        leg = (length - 2) / 3;
        crew = Enumerable.Range(0, 3).Select(_ => new WaterCarrier(resources)).ToArray();
        tank.Items.GiveProduced(new GoodAmount("Water", 30));
    }

    private int Home(int i) => relay ? i * (leg + 1) : 0;
    private int Goal(int i) => relay ? Home(i) + leg : length;
    private bool Full(int i) => hands ? crew[i].Hands.IsCarrying : crew[i].Stock == 1;
    private void Pick(int i)
    {
        var w = crew[i];
        if (hands)
        {
            tank.Items.TakeExisting(Unit);
            w.Hands.PutGoodsInHands(new CarriedGood(Unit, CarriedGoodType.Available));
        }
        else
        {
            w.Reserver.ReserveExactStockAmount(tank.Items, Unit);
            Require(w.Equipment.TryFill(tank.Items, w.Reserver), "Pickup failed");
        }
        action[i] = 'F';
    }

    private void Drop(int i)
    {
        var w = crew[i];
        if (hands)
        {
            Require(w.Hands.CarriedGood.GoodAmount.Equals(Unit), "Wrong cargo");
            w.Hands.EmptyHands();
            outlet.Items.GiveExisting(Unit);
        }
        else w.Pass(outlet.Items);
        action[i] = 'D';
    }

    private void Meet(int i)
    {
        var a = crew[i];
        var b = crew[i + 1];
        if (!Full(i) || Full(i + 1) || !a.At(Goal(i)) || !b.At(Home(i + 1))) return;
        action[i] = action[i + 1] = 'H';
        if (++progress[i] < exchange) return;
        progress[i] = 0;
        if (hands)
        {
            var cargo = a.Hands.CarriedGood;
            a.Hands.EmptyHands();
            b.Hands.PutGoodsInHands(cargo);
        }
        else a.Pass(b.Bucket);
        action[i] = 'P';
        action[i + 1] = 'R';
    }

    private void Tick()
    {
        Array.Fill(action, '-');
        // Select every meeting before moving or dispensing. A worker cannot
        // receive an outgoing bucket that just arrived in the same tick.
        if (relay)
        {
            Meet(0);
            if (action[1] == '-') Meet(1);
        }
        bool filled = false, delivered = false;
        for (int i = 0; i < crew.Length; i++)
        {
            var worker = crew[i];
            if (action[i] == '-')
            {
                bool loaded = Full(i);
                int target = loaded ? Goal(i) : Home(i);
                if (!worker.At(target))
                {
                    action[i] = 'W';
                    worker.WalkTo(target);
                    continue;
                }
                if (!loaded && target == 0 && tank.Water > 0 && !filled)
                {
                    Pick(i);
                    filled = true;
                }
                if (loaded && target == length && !delivered)
                {
                    Drop(i);
                    delivered = true;
                }
            }
            worker.Wait();
        }
        Require(tank.Water + outlet.Water + crew.Sum(w => w.Stock + (w.Hands.IsCarrying ? 1 : 0)) == 30 &&
            crew.All(w => !w.Reserver.HasReservedStock && !w.Reserver.HasReservedCapacity &&
                w.Bucket.ReservedCapacity("Water") == 0 && (!w.Hands.IsCarrying || (hands && w.Hands.CarriedGood.GoodAmount.Equals(Unit)))),
            "Unbalanced transfer");
        resources.ThrowIfSaveUnsafe();
    }

    private void Record(TextWriter trace)
    {
        trace.Write($"{tank.Water},{outlet.Water}");
        for (int i = 0; i < 3; i++)
            trace.Write(FormattableString.Invariant($",{crew[i].Position:R},{(Full(i) ? 1 : 0)},{action[i]}"));
        trace.WriteLine();
    }

    internal static void Run(string folder)
    {
        using var log = File.CreateText(Path.Combine(folder, "arrivals.csv"));
        foreach (int length in Enumerable.Range(1, 19).Select(i => 3 * i + 2))
            foreach (bool hands in new[] { false, true })
                foreach (int exchange in new[] { 0, 1, 2 })
                {
                    using var race = new CourseBench(length, hands, exchange);
                    var name = (hands ? "hands" : "bucket") + exchange;
                    using var trace = File.CreateText(Path.Combine(folder, $"{length}-{name}.csv"));
                    var arrivals = new List<int>();
                    Array.Fill(race.action, '-');
                    race.Record(trace);
                    for (int tick = 1; arrivals.Count < 30; tick++)
                    {
                        Require(tick < 2000, "Crew stalled");
                        race.Tick();
                        race.Record(trace);
                        if (race.outlet.Water > arrivals.Count) arrivals.Add(tick);
                    }
                    log.WriteLine($"{length},{name},{string.Join(",", arrivals)}");
                    if (length == 23) Debug.Log($"BENCH {name} first={arrivals[0]} sixth={arrivals[5]} last={arrivals.Last()}");
                }
    }

    public void Dispose()
    {
        foreach (var w in crew) w.Dispose();
        tank.Dispose();
        outlet.Dispose();
    }
}
