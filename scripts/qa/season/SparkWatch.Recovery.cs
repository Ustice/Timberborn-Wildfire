using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.PrioritySystem;
using Timberborn.Stockpiles;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

public sealed partial class SparkWatch
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private T Recovery<T>(string name) => (T)typeof(StructureRecoveryFragment).GetField(name, Private).GetValue(recovery);
    private long observed = -1;

    private void RecoverBakery(Action<string> save, SpeedManager speed, long revision)
    {
        if (++reviewFrames == 16)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "recovery.png"));
        if (reviewFrames < 20 || revision == observed) return;
        observed = revision;
        // This unpowered Bakery must warn about the lost batch, without a power warning.
        // The district access advisory, if present, occupies a separate line.
        string cost = $"10 {loc.T("Good.Gear.PluralDisplayName")}, " +
            $"15 {loc.T("Good.Log.PluralDisplayName")}, 15 {loc.T("Good.Plank.PluralDisplayName")}";
        string price = Recovery<Label>("_description").text.Split('\n')[0];
        if (price != loc.T("Wildfire.Recovery.Workshop", cost))
            throw new InvalidDataException($"Unexpected Bakery reconstruction description: {price}");
        var stock = selected.GetComponent<Manufactory>().Inventory;
        var button = Recovery<Button>("_button");
        var result = Recovery<Label>("_result").text;
        Debug.Log($"BAKERY rev={revision} flour={stock.AmountInStock("WheatFlour")} bread={stock.AmountInStock("Bread")} button={button.enabledInHierarchy} result={result}");
        if (stock.IsEmpty || Recovery<EntityComponent>("_entity") != selected.GetComponent<EntityComponent>() ||
            button.panel == null || button.resolvedStyle.display == DisplayStyle.None ||
            button.text != loc.T("Wildfire.Recovery.Salvage"))
            throw new InvalidDataException("Expected an order that preserves the Bakery stock");
        if (!button.enabledInHierarchy)
        {
            if (revision >= 560) throw new InvalidDataException("Bakery still blocked");
            speed.ChangeSpeed(3);
            return;
        }
        selected.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        save("stocked");
        typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(recovery, null);
        result = Recovery<Label>("_result").text;
        Debug.Log($"BAKERY result={result}");
        if (result != loc.T("Wildfire.Recovery.Started")) throw new InvalidDataException("Order refused");
        save("ordered");
        checkpointed = true;
    }

    private bool finished;

    private void ResumeBakery(Action<string> save, SpeedManager speed, long revision)
    {
        if (++reviewFrames == 16)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "recovery.png"));
        if (reviewFrames < 20 || revision == observed) return;
        observed = revision;
        var machine = selected.GetComponent<Manufactory>();
        if (machine.CurrentRecipe?.Id != "Bread" || selected.GetComponent<WorkplacePriority>().Priority != Priority.VeryHigh)
            throw new InvalidDataException("Lost recipe or staffing priority");
        if (revision == 0)
        {
            if (!selected.IsUnfinished || !selected.GetComponent<ConstructionSite>().Inventory.IsEmpty)
                throw new InvalidDataException("Expected a fresh unpaid order");
            speed.ChangeSpeed(3);
        }
        if (revision % 60 == 0)
        {
            var cost = selected.GetComponent<ConstructionSite>().Inventory;
            Debug.Log($"BAKERY rev={revision} logs={cost.AmountInStock("Log")} gears={cost.AmountInStock("Gear")} planks={cost.AmountInStock("Plank")} finished={selected.IsFinished}");
        }
        if (revision > 800)
        {
            save("stalled");
            throw new TimeoutException("Bakery did not reopen");
        }
        if (!selected.IsFinished) return;
        if (!finished)
        {
            save("paid");
            finished = true;
            speed.ChangeSpeed(3);
            return;
        }
        if (machine.Inventory.AmountInStock("Bread") == 0) return;
        save("bread");
        checkpointed = true;
    }
}
