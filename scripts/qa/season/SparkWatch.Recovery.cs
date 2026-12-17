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

    // Create storage capacity away from the Bakery. Native haulers must empty the workshop.
    private void MakeRoom(int x, int y, string good)
    {
        var warehouse = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == new Vector3Int(x, y, 5) && b.GetComponent<Stockpile>());
        var stock = warehouse.GetComponent<Stockpile>().Inventory;
        if (stock.AmountInStock(good) != 1200) throw new InvalidDataException("Expected full warehouse");
        stock.TakeExisting(new GoodAmount(good, 400));
    }

    private void RecoverBakery(Action<string> save, SpeedManager speed, long revision)
    {
        if (++reviewFrames < 20 || revision == observed) return;
        observed = revision;
        var stock = selected.GetComponent<Manufactory>().Inventory;
        var button = Recovery<Button>("_button");
        var result = Recovery<Label>("_result").text;
        if (revision % 40 == 0 || stock.IsEmpty)
            Debug.Log($"BAKERY rev={revision} flour={stock.AmountInStock("WheatFlour")} bread={stock.AmountInStock("Bread")} button={button.enabledInHierarchy} result={result}");
        if (revision == 0)
        {
            Debug.Log($"BAKERY price={Recovery<Label>("_description").text}");
            if (Recovery<EntityComponent>("_entity") != selected.GetComponent<EntityComponent>() ||
                button.panel == null || button.resolvedStyle.display == DisplayStyle.None ||
                button.enabledInHierarchy || result != loc.T("Wildfire.Recovery.ClearWorkshop"))
                throw new InvalidDataException("Expected visible, blocked Bakery order");
            MakeRoom(45, 44, "WheatFlour");
            MakeRoom(43, 47, "Bread");
            // The district has a labor shortage. Test a non-default staffing order across replacement.
            selected.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            save("room");
            speed.ChangeSpeed(3);
            return;
        }
        if (!stock.IsEmpty && button.enabledInHierarchy)
            throw new InvalidDataException("Bakery offered a rebuild with surviving goods");
        if (!button.enabledInHierarchy && revision < 560) return;
        save("empty");
        if (!stock.IsEmpty || !button.enabledInHierarchy) throw new InvalidDataException("Bakery still blocked");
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
        if (++reviewFrames < 20 || revision == observed) return;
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
