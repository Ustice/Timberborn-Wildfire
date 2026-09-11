using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.Planting;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>A pending order is visible and cancellable on its selected native plant.</summary>
public sealed class FertilizerDesignationFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly TimberbornFertilizeDesignationService _orders;
    private readonly TimberbornFireRuntime _runtime;
    private VisualElement _root = null!;
    private BlockObject? _plant;

    public FertilizerDesignationFragment(ILoc loc, TimberbornFertilizeDesignationService orders,
        TimberbornFireRuntime runtime)
    { _loc = loc; _orders = orders; _runtime = runtime; }

    public VisualElement InitializeFragment()
    {
        _root = new VisualElement { name = "WildfireFertilizerOrder" };
        _root.style.paddingLeft = 8; _root.style.paddingRight = 8;
        _root.style.paddingTop = 6; _root.style.paddingBottom = 6;
        var label = new Label(_loc.T("Wildfire.Fertilizer.Pending"));
        label.style.whiteSpace = WhiteSpace.Normal;
        _root.Add(label);
        _root.Add(new Button(Cancel) { text = _loc.T("Wildfire.Fertilizer.Cancel") });
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _plant = entity.GetComponent<Plantable>() is not null ? entity.GetComponent<BlockObject>() : null;
        UpdateFragment();
    }
    public void ClearFragment() { _plant = null; _root.style.display = DisplayStyle.None; }
    public void UpdateFragment() => _root.style.display = TryPendingCell(out _) ? DisplayStyle.Flex : DisplayStyle.None;

    private bool TryPendingCell(out int cell)
    {
        cell = -1;
        if (_plant is null || !_plant || !_plant.Positioned || _plant.IsPreview ||
            _runtime.InitializedGrid is not { } grid) return false;
        var p = _plant.CoordinatesAtBaseZ;
        if ((uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth) return false;
        cell = grid.ToIndex(p.x, p.y, p.z);
        return _orders.HasFertilizeDesignation(cell);
    }
    private void Cancel()
    {
        if (TryPendingCell(out int cell)) _orders.RemoveFertilizeDesignation(cell);
        UpdateFragment();
    }
}
