using Timberborn.BaseComponentSystem;
using Timberborn.ConstructionSites;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.FireSafety;

// A reservation still sits on the shelf. Watch physical stock until it leaves,
// not the allowed good, free capacity or the amount available for a new job.
internal sealed class SelectedStockWarnings
{
    private readonly List<Inventory> _inventories = new();
    private bool _tank;
    internal bool Dirty { get; private set; }

    internal void Watch(BaseComponent entity)
    {
        Clear();
        _tank = entity.GetComponent<TemplateSpec>() is { } template && TankContents.IsTank(template.TemplateName);
        var materials = entity.GetComponent<ConstructionSite>()?.Inventory;
        foreach (var inventory in entity.GetComponentsAllocating<Inventory>())
        {
            if (ReferenceEquals(inventory, materials)) continue;
            inventory.InventoryStockChanged += StockChanged;
            _inventories.Add(inventory);
        }
        Dirty = _inventories.Count > 0;
    }

    private void StockChanged(object sender, InventoryStockChangedEventArgs args) => Dirty = true;

    internal void Clear()
    {
        foreach (var inventory in _inventories) inventory.InventoryStockChanged -= StockChanged;
        _inventories.Clear();
        Dirty = false;
    }

    internal StockWarning[] Read()
    {
        Dirty = false;
        Dictionary<string, StockWarning>? warnings = null;
        foreach (var inventory in _inventories)
        foreach (var item in inventory.Stock)
        {
            if (item.Amount <= 0) continue;
            var id = item.GoodId;
            if (WarningKey(TimberbornResourceFuelCatalog.Default.Lookup(id), _tank) is not { } key) continue;
            warnings ??= new(StringComparer.Ordinal);
            warnings.TryGetValue(id, out var previous);
            warnings[id] = new(id, previous.Amount + item.Amount, key);
        }
        return warnings?.Values.OrderBy(w => w.GoodId, StringComparer.Ordinal).ToArray() ?? Array.Empty<StockWarning>();
    }

    internal static string? WarningKey(TimberbornResourceFuelProfile good, bool tank = false) => good switch
    {
        { Known: false } => null,
        { CanExplode: true, ResourceId: TimberbornResourceFuelProfile.WheatFlour } => "Wildfire.Stock.Flour",
        { CanExplode: true } => "Wildfire.Stock.Explosive",
        { Contaminated: true } => "Wildfire.Stock.Contaminated",
        _ when tank && TankContents.Flares(good.ResourceId) => "Wildfire.Stock.OilTank",
        { Flammability: 3, FuelValue: > 0 } => "Wildfire.Stock.Flammable",
        _ => null
    };
}

internal readonly record struct StockWarning(string GoodId, int Amount, string Key);
