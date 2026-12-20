using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Research;

public sealed partial class AshWatch
{
    private bool mismatch;
    private Inventory warehouse;

    // Fill the private test flag before the day starts. Once time runs, the
    // only intervention is changing which grade the warehouse accepts.
    private void CheckMismatch(Action<string> save, SpeedManager speed, Action quit, long revision)
    {
        const string clean = "FertileAsh", dirty = "ContaminatedAsh";
        var bin = output.Inventory;
        if (stage == 0)
        {
            var store = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                    b.Coordinates == new Vector3Int(61, 69, 16) && b.GetComponent<SingleGoodAllower>());
            warehouse = store.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile");
            if (warehouse.UnreservedAmountInStock("Kohlrabi") != 64 || bin.TotalAmountInStock != 0)
                throw new InvalidDataException("Unexpected opening stock");
            warehouse.TakeConsumed(new GoodAmount("Kohlrabi", 64));
            warehouse.GetComponent<SingleGoodAllower>().Allow(clean);
            bin.GiveProduced(new GoodAmount(dirty, 20));
            stage = 1;
            speed.ChangeSpeed(3);
            return;
        }
        if (stage == 3) { quit(); return; }
        if (stage == 1 && revision < 55) return;
        if (stage == 2 && revision < 220 && (warehouse.AmountInStock(dirty) < 20 || bin.AmountInStock(clean) == 0)) return;

        string name = stage == 1 ? "different" : "matching";
        string label = Control<Label>("_status").text;
        Debug.Log($"ASH_STORE {name} step={revision} fertile={bin.AmountInStock(clean)} tainted={bin.AmountInStock(dirty)} stored={warehouse.AmountInStock(dirty)} text={label}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
        save(name);
        if (stage == 1) warehouse.GetComponent<SingleGoodAllower>().Allow(dirty);
        stage++;
        speed.ChangeSpeed(3);
    }
}
