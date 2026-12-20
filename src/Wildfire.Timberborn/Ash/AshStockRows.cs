using Timberborn.InventorySystem;
using Timberborn.InventorySystemUI;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Ash;

// Timberborn's simple output panel only knows about the plant inventory.
// Keep its rows and empty-state logic, adding the other output in the same
// box. Both ash grades share a limit, so only the flag header shows it.
internal sealed class AshStockRows
{
    private readonly VisualElement _emptySlot = new();
    private InformationalRow[] _rows = Array.Empty<InformationalRow>();
    private Label? _empty;
    private readonly InformationalRowsFactory _factory;

    internal AshStockRows(InformationalRowsFactory factory) => _factory = factory;

    internal void Attach(VisualElement fragments, Inventory inventory)
    {
        var panel = fragments?.Q("SimpleOutputInventoryFragment")?.Q("InventoryFragment");
        if (panel?.Q<Label>("IsEmpty") is not { } empty) return;
        _empty = empty;
        // The game sets the label's own display every frame. Gate it at
        // its parent so both inventories have to be empty to show it.
        panel.Insert(panel.IndexOf(empty), _emptySlot);
        _emptySlot.Add(empty);
        _rows = _factory.CreateRowsWithoutLimits(inventory, panel).ToArray();
        Refresh();
    }

    internal void Refresh()
    {
        if (_empty is null) return;
        bool stocked = false;
        foreach (var row in _rows)
        {
            if (row.CurrentAmount == 0) row.Hide();
            else
            {
                row.ShowUpdated();
                stocked = true;
            }
        }
        _emptySlot.style.display = stocked ? DisplayStyle.None : DisplayStyle.Flex;
    }

    internal void Clear()
    {
        if (_empty is null) return;
        foreach (var row in _rows) row.Root.RemoveFromHierarchy();
        _rows = Array.Empty<InformationalRow>();
        var panel = _emptySlot.parent;
        panel.Insert(panel.IndexOf(_emptySlot), _empty);
        _emptySlot.RemoveFromHierarchy();
        _empty = null;
    }
}
