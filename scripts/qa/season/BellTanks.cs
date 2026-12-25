using System.IO;
using System.Collections.Generic;
using Timberborn.BehaviorSystem;
using Timberborn.EnterableSystem;
using Timberborn.WorkSystem;
using System.Linq;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

// Optional changes to district storage on private copies. Never issue
// volunteer orders or touch the intake, reservations or carried goods.
internal sealed class BellTanks(EntityRegistry entities)
{
    private bool spendWater = File.Exists(Path.Combine(GroveDrill.Directory, "bell-space"));
    private Inventory[] filtered;
    private bool closed;
    private readonly List<BorrowedDutyExecutor> carryingAtLoad = new();

    internal BellWaterLedger StartLedger(Inventory rack)
    {
        var path = Path.Combine(GroveDrill.Directory, "bell-backup");
        if (!File.Exists(path)) return null;
        var ledger = new BellWaterLedger();
        var tanks = WaterTanks();
        foreach (var tank in tanks) ledger.Tank(tank);
        // A volunteer may return to the bell just before an unrelated tank refill.
        // Record both destinations in the same callback order.
        ledger.Tank(rack);
        var mode = File.ReadAllText(path);
        closed = mode == "resume-filters";
        if (closed || mode == "wet-filters") filtered = tanks;
        foreach (var worker in entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>()))
        {
            if (!worker) continue;
            bool resume = mode == "resume-dry";
            ledger.Volunteer(worker, resume);
            if (resume && worker.GetComponent<WardenEquipment>().Loaded) carryingAtLoad.Add(worker);
        }
        return ledger;
    }

    // Re-entering a workshop can mean waiting for supplies. Require actual
    // production, with the saved bucket gone, before reporting a return.
    private void ObserveProduction(long tick)
    {
        for (int i = carryingAtLoad.Count - 1; i >= 0; --i)
        {
            var actor = carryingAtLoad[i];
            if (!actor || actor.Phase != BorrowedDutyPhase.Idle || actor.GetComponent<WardenEquipment>().Loaded) continue;
            var worker = actor.GetComponent<Worker>();
            if (!worker.Employed || !worker.Workplace || !actor.GetComponent<WorkerWorkingHours>().AreWorkingHours) continue;
            var shop = worker.Workplace.GetComponent<Enterable>();
            if (!shop || !ReferenceEquals(shop, actor.GetComponent<Enterer>().CurrentBuilding) ||
                actor.GetComponent<BehaviorManager>().RunningExecutor.Name != "ProduceExecutor") continue;
            var employer = worker.Workplace.GetComponent<EntityComponent>().EntityId;
            Debug.Log($"BELL_PRODUCING tick={tick} actor={actor.EntityId:N} employer={employer:N}");
            carryingAtLoad.RemoveAt(i);
        }
    }

    internal void Observe(long tick)
    {
        if (carryingAtLoad.Count != 0) ObserveProduction(tick);
        if (spendWater && tick == 16360)
        {
            spendWater = false;
            MakeTankSpace(tick);
        }
        if (filtered == null || tick < (closed ? 16338 : 16325)) return;
        closed = !closed;
        if (filtered.Length != 4) throw new InvalidDataException("Expected four tanks");
        foreach (var tank in filtered)
        {
            var filter = tank.GetComponent<SingleGoodAllower>();
            if (closed)
            {
                if (filter.AllowedGood != "Water") throw new InvalidDataException("Unexpected filter");
                filter.Disallow();
            }
            else filter.Allow("Water");
        }
        Debug.Log($"BELL_FILTERS tick={tick} closed={closed}");
        if (!closed) filtered = null;
    }

    private Inventory[] WaterTanks() => entities.Entities
        .Where(e => e.GetComponent<TemplateSpec>()?.TemplateName == "SmallTank.Folktails")
        .Select(e => e.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile"))
        .ToArray();

    private void MakeTankSpace(long tick)
    {
        var tanks = WaterTanks();
        const string waterId = WardenEquipment.WaterId;
        var demand = new GoodAmount(waterId, 10);
        if (tanks.Length != 4 || tanks.Any(i => i.UnreservedAmountInStock(waterId) < demand.Amount))
            throw new InvalidDataException("Expected four tanks with spare water");
        int before = tanks.Sum(i => i.AmountInStock(waterId));
        foreach (var tank in tanks) tank.TakeConsumed(demand);
        int after = tanks.Sum(i => i.AmountInStock(waterId));
        if (before - after != tanks.Length * demand.Amount) throw new InvalidDataException("Tank debit mismatch");
        Debug.Log($"BELL_SPACE tick={tick} before={before} after={after}");
    }
}
