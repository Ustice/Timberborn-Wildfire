using System;
using System.IO;
using Timberborn.Goods;
using Timberborn.SimpleOutputBuildings;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Research;

public sealed partial class AshWatch
{
    private bool capacity;
    private float showMixedAt;
    private int stage;
    private static readonly int[] StockSteps = { 13, 31, 58, 105 };

    // Shorten the shift on a disposable copy, then reopen the workplace
    // while the bin is still full. Only one slot is freed for collection.
    private void CheckCapacity(Action<string> save, SpeedManager speed, Action quit, long revision)
    {
        var bin = output.Inventory;
        if (stage == 0)
        {
            bin.GiveProduced(new GoodAmount("FertileAsh", 20));
            hours.WorkedPartOfDay = 1f / 24;
            speed.ChangeSpeed(3);
            stage++;
        }
        if (stage > 5)
        {
            if (revision >= 125) quit();
            return;
        }
        if (stage == 5)
        {
            // Keep the clock paused until the panel refreshes. A hauler can
            // otherwise take the berries before a frame ever shows the mix.
            if (Time.unscaledTime < showMixedAt) return;
        }
        else if (revision < StockSteps[stage - 1]) return;

        var box = Control<Label>("_status").parent.parent.Q("SimpleOutputInventoryFragment");
        var empty = box.Q<Label>("IsEmpty");
        bool visible = empty.worldBound.height > 0 && empty.resolvedStyle.display != DisplayStyle.None;
        Debug.Log($"ASH_CAP stage={stage} work={hours.AreWorkingHours} stock={bin.TotalAmountInStock} warn={bareWarning.IsActive} empty={visible}");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"stock-{stage}.png"));
        save($"stock-{stage}");
        if (stage == 2) hours.WorkedPartOfDay = 16f / 24;
        if (stage == 3) bin.TakeConsumed(new GoodAmount("FertileAsh", 1));
        if (stage == 4)
        {
            bin.TakeConsumed(new GoodAmount("FertileAsh", 2));
            bin.GiveProduced(new GoodAmount("ContaminatedAsh", 2));
            output.GetComponent<SimpleOutputInventory>().Inventory.GiveProduced(new GoodAmount("Berries", 3));
        }
        stage++;
        if (stage == 5) showMixedAt = Time.unscaledTime + 1;
        else speed.ChangeSpeed(3);
    }
}
