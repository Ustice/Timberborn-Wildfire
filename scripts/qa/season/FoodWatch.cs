using System.Collections.Generic;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.SimpleOutputBuildings;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Research;

// A stock snapshot hides what was delivered and taken between dawns.
// Track both directions in the native stores, without reserving any goods.
internal sealed class FoodWatch(IDayNightCycle clock)
{
    private const string Crop = "Kohlrabi";
    private readonly Dictionary<Inventory, string> stores = new();

    internal void Start(EntityRegistry registry)
    {
        foreach (var entity in registry.Entities)
        {
            var block = entity.GetComponent<BlockObject>();
            if (!block || block.IsPreview || !block.Positioned) continue;
            var stockpile = entity.GetComponent<Stockpile>();
            if (stockpile) Bind(stockpile.Inventory, "store", block);
            if (entity.GetComponent<TemplateSpec>().TemplateName == "FarmHouse.IronTeeth")
                Bind(entity.GetComponent<SimpleOutputInventory>().Inventory, "farm", block);
        }
    }

    private void Bind(Inventory inventory, string kind, BlockObject block)
    {
        if (!inventory) return;
        var p = block.Coordinates;
        string label = $"{kind} {p.x},{p.y},{p.z}";
        stores.Add(inventory, label);
        Debug.Log($"FOOD open {label} stock={inventory.AmountInStock(Crop)}");
        inventory.InventoryStockChanged += Changed;
    }

    private void Changed(object sender, InventoryStockChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId != Crop) return;
        var inventory = (Inventory)sender;
        Debug.Log($"FOOD move {stores[inventory]} day={clock.DayNumber} time={clock.DayProgress:R} " +
            $"amount={change.GoodAmount.Amount} stock={inventory.AmountInStock(Crop)} type={change.StockChangeType}");
    }

    internal void Stop()
    {
        foreach (var pair in stores)
        {
            pair.Key.InventoryStockChanged -= Changed;
            Debug.Log($"FOOD close {pair.Value} stock={pair.Key.AmountInStock(Crop)}");
        }
    }
}
