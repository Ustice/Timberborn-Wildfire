using Timberborn.Localization;
using Timberborn.TooltipSystem;
using Timberborn.Workshops;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

// Timberborn builds a new set of inventory rows on selection and recipe changes.
// Look up the native row once, then update its tooltip as stock arrives or leaves.
internal sealed class WorkshopStockHints
{
    private readonly ILoc _loc;
    private readonly ITooltipRegistrar _tips;
    private readonly TimberbornFireRuntime _runtime;

    internal WorkshopStockHints(ILoc loc, ITooltipRegistrar tips, TimberbornFireRuntime runtime) =>
        (_loc, _tips, _runtime) = (loc, tips, runtime);

    private Manufactory? _workshop;
    private readonly Dictionary<string, VisualElement?> _rows = new();
    private readonly Dictionary<VisualElement, string> _hints = new();
    internal bool Pending { get; private set; }

    internal void Watch(Manufactory workshop)
    {
        if (!workshop) return;
        _workshop = workshop;
        workshop.RecipeChanged += OnRecipeChanged;
        Pending = true;
    }

    private void OnRecipeChanged(object sender, EventArgs args) => Pending = true;

    internal void Clear()
    {
        if (_workshop) _workshop!.RecipeChanged -= OnRecipeChanged;
        _workshop = null;
        Pending = false;
        _rows.Clear();
        _hints.Clear();
    }

    internal void Refresh(VisualElement panel)
    {
        if (!Pending)
        {
            foreach (var row in _hints.Keys.ToArray()) _hints[row] = string.Empty;
            return;
        }
        Pending = false;
        _rows.Clear();
        _hints.Clear();
        // The list has no public IDs. Match its localized plural names, the same
        // keys Timberborn displays. Keep ambiguous or unknown hazards inline.
        foreach (var list in panel.Query<ScrollView>("Content").ToList())
        foreach (var row in list.contentContainer.Children())
        {
            if (row.Q<Label>("Amount") is null || row.Q<Label>("Limit") is null ||
                row.Q<Label>("Name") is not { } name) continue;
            if (!_rows.TryAdd(name.text, row)) _rows[name.text] = null;
        }
    }

    internal bool Show(StockWarning warning, string description)
    {
        if (!_workshop || _rows.Count == 0) return false;
        string name = _loc.T($"Good.{warning.GoodId}.PluralDisplayName");
        if (!_rows.TryGetValue(name, out var row) || row is null) return false;
        if (!_hints.ContainsKey(row))
        {
            row.pickingMode = PickingMode.Position;
            _tips.RegisterUpdatable(row, () => _runtime.FireResponseEnabled && _hints.TryGetValue(row, out var hint)
                ? hint : string.Empty);
        }
        _hints[row] = description;
        return true;
    }
}
