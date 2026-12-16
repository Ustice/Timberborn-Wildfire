using System.IO;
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

    internal BellWaterLedger StartLedger()
    {
        var path = Path.Combine(GroveDrill.Directory, "bell-backup");
        if (!File.Exists(path)) return null;
        var ledger = new BellWaterLedger();
        var tanks = WaterTanks();
        foreach (var tank in tanks) ledger.Tank(tank);
        var mode = File.ReadAllText(path);
        closed = mode == "resume-filters";
        if (closed || mode == "wet-filters") filtered = tanks;
        foreach (var worker in entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>()))
            if (worker) ledger.Volunteer(worker);
        return ledger;
    }

    internal void Observe(long tick)
    {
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
