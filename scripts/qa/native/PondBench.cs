using System.Runtime.Serialization;
using Timberborn.Goods;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class PondBench
{
    internal static void Run(string directory)
    {
        var rows = File.ReadAllLines(Environment.GetEnvironmentVariable("NATIVE_ROUTES"));
        var arrivals = File.ReadLines(Path.Combine(directory, "arrivals.csv"))
            .Where(row => row.StartsWith("23,bucket0,") || row.StartsWith("23,bucket1,"));
        Require(rows.SequenceEqual(arrivals), "Recorded dispatch routes no longer match native travel");
        var routes = new PondRoutes(rows);
        foreach (bool pass in new[] { false, true }) Serve(routes.Assign(pass, 3, 50), pass);
        using var whole = new BrigadeBench.Store("Reserve");
        whole.Items.GiveProduced(new GoodAmount("Water", 30));
        Require(!PondPayment.TrySpend(whole.Items, new WaterReserve(1), 30, 6) && whole.Water == 30,
            "Full release ignored the floor");
        Require(PondPayment.TrySpend(whole.Items, new WaterReserve(0), 30, 6) && whole.Water == 0,
            "Full release did not balance");
        Debug.Log("BENCH verified paid pond orders and protected stock");
    }

    private static void Serve(PondOrder order, bool pass)
    {
        var water = typeof(IWaterService).Assembly;
        var changes = (IWaterRemovalService)Activator.CreateInstance(water.GetType("Timberborn.WaterSystem.WaterChangeService", true));
        var service = (IWaterService)FormatterServices.GetUninitializedObject(water.GetType("Timberborn.WaterSystem.WaterService", true));
        Set(service, "_waterChangeService", changes);
        var cell = new Vector3Int(3, 4, 3);
        var pond = new BenchColumn(cell, 0, changes);
        using var supply = new BrigadeBench.Store("Tank");
        supply.Items.GiveProduced(new GoodAmount("Water", 30));
        using var other = new WaterCarrier(new NativeResourceCoordinator());
        other.Reserver.ReserveExactStockAmount(supply.Items, new GoodAmount("Water", 8));
        bool Pour() => PondPayment.TryPour(supply.Items, new WaterReserve(20), service, cell);
        for (int t = 0; t <= 130; t++)
        {
            int interval = pass ? 10 : 1;
            int expected = (t >= 77 ? 1 : 0) + (t >= 77 + interval ? 1 : 0);
            order.Advance(t, t == 11, Pour);
            Require(order.Delivered == expected && order.Denied == (t >= 77 + interval * 2), "Delivery timing changed");
            Require(supply.Water == 30 - expected && supply.Items.UnreservedAmountInStock("Water") == 22 - expected,
                "Reserved water was consumed");
            pond.Complete();
            Require(pond.Depth == expected * .2f, "Unexpected pond water");
        }
        other.Reserver.UnreserveStock();
        Require(supply.Items.UnreservedAmountInStock("Water") == 28 && order.Finished, "Failed to release prior claim");
    }
}
