using Timberborn.InventorySystem;
using Timberborn.InventorySystemUI;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireSafety;

// Dedicated input inventories aren't shown by the game's workplace fragments.
// Let the native factory choose the goods, icons, arrows and stock limits.
internal sealed class SupplyRows
{
    private readonly InformationalRowsFactory _factory;
    internal SupplyRows(InformationalRowsFactory factory) => _factory = factory;

    private Inventory? _inventory;
    private InformationalRow[] _rows = Array.Empty<InformationalRow>();

    internal VisualElement Root { get; } = new();

    internal void Show(Inventory inventory)
    {
        if (!ReferenceEquals(_inventory, inventory))
        {
            Clear();
            _rows = _factory.CreateRowsWithLimits(inventory, Root).ToArray();
            _inventory = inventory;
        }
        foreach (var row in _rows) row.ShowUpdated();
    }

    // Native goods rows count stock. Reserved space tracks a separate delivery
    // from booking through pickup until the worker unloads or cancels.
    internal void ShowWithDeliveries(Inventory? inventory, Label delivery, ILoc loc, bool includeFoam)
    {
        if (inventory is null) Clear();
        else Show(inventory);
        int water = inventory?.ReservedCapacity(WardenEquipment.WaterId) ?? 0;
        int foam = includeFoam ? inventory?.ReservedCapacity(WardenStation.FoamId) ?? 0 : 0;
        delivery.text = (water, foam) switch
        {
            (> 0, > 0) => loc.T("Wildfire.Warden.IncomingBoth", water, foam),
            (> 0, _) => loc.T("Wildfire.Warden.Incoming", water),
            (_, > 0) => loc.T("Wildfire.Warden.IncomingFoam", foam),
            _ => string.Empty
        };
        delivery.style.display = delivery.text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
    }

    internal void Clear()
    {
        Root.Clear();
        _rows = Array.Empty<InformationalRow>();
        _inventory = null;
    }
}
