using Timberborn.InventorySystem;
using Timberborn.InventorySystemUI;
using UnityEngine.UIElements;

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

    internal void Clear()
    {
        Root.Clear();
        _rows = Array.Empty<InformationalRow>();
        _inventory = null;
    }
}
