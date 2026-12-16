using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class TankPickupBench
{
    internal static void Run()
    {
        var host = new GameObject("Emergency tank");
        try
        {
            var tank = Empty<Inventory>();
            Bind(host, Empty<EntityComponent>(), tank, new Inventories(), new TemplateSpec { TemplateName = "SmallTank.Folktails" });
            ConfigureStorage(tank, Goods("Water"), StorableGood.CreateGiveableAndTakeable("Water"), "Stockpile", 30);
            tank.GiveExisting(new GoodAmount("Water", 16));
            var resources = new NativeResourceCoordinator();
            using var first = new WaterCarrier(resources);
            using var second = new WaterCarrier(resources);
            int loads = 0;
            bool Fill(WaterCarrier worker, bool arrived = true) =>
                worker.Equipment.TryFillFromTank(tank, () => arrived, () => loads++);
            Require(!Fill(first, false), "Filled before reaching the entrance");
            tank.ReserveStock(WardenEquipment.Bucket);
            Require(!Fill(first) && loads == 0 && first.Stock == 0 && tank.AmountInStock("Water") == 16,
                "Claimed a reserved drink or broke the minimum");
            tank.UnreserveStock(WardenEquipment.Bucket);
            Require(Fill(first) && !Fill(second) && first.Stock == 1 && second.Stock == 0 &&
                tank.AmountInStock("Water") == 15 && loads == 1 && !first.Equipment.Primed, "Changed emergency reserve");
            tank.GiveExisting(WardenEquipment.Bucket);
            Require(!Fill(first) && Fill(second) && loads == 2 && first.Stock == 1 && second.Stock == 1 &&
                tank.AmountInStock("Water") == 15, "Duplicate fill or lost replenishment");
            Debug.Log("BENCH tank backup arrival, priority, one spare, two workers, replenishment");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
}
