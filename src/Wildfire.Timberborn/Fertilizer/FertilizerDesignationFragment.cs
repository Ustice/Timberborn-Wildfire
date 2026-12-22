using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using UnityEngine.UIElements;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Show both the ash already in the soil and any unfulfilled order.</summary>
public sealed class FertilizerDesignationFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly TimberbornFertilizeDesignationService _orders;
    private readonly TimberbornFireRuntime _runtime;
    private readonly PlantingService _planting;
    private VisualElement _root = null!, _pending = null!;
    private Label _soil = null!, _delivery = null!;
    private string? _status;
    private BlockObject? _plant;
    private LivingNaturalResource? _resource;
    private PlantAshReading _shown;

    public FertilizerDesignationFragment(ILoc loc, TimberbornFertilizeDesignationService orders,
        TimberbornFireRuntime runtime, PlantingService planting)
    {
        _loc = loc;
        _orders = orders;
        _runtime = runtime;
        _planting = planting;
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireFertilizerOrder");
        _soil = FirePanel.Text();
        _root.Add(_soil);
        _pending = new VisualElement();
        _delivery = FirePanel.Text();
        _pending.Add(_delivery);
        _pending.Add(FirePanel.ActionButton(_loc.T("Wildfire.Fertilizer.Cancel"), Cancel));
        _root.Add(_pending);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _plant = entity.GetComponent<Plantable>() is not null ? entity.GetComponent<BlockObject>() : null;
        _resource = _plant?.GetComponent<LivingNaturalResource>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _plant = null;
        _resource = null;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (!TryCell(out int cell)) { _root.style.display = DisplayStyle.None; return; }
        // Keep the plot order editable after death. LooseAshFragment shows
        // gatherable units at the roots, excluding any dose worked into soil.
        var reading = _resource is not { IsDead: true } && _runtime.IsWildfireEnabled() &&
            _runtime.TryObserveFireField(out var field) && cell < field.TransportFields.Count
            ? PlantAshReading.Read(field.TransportFields[cell])
            : default;
        var progress = _orders.Orders.Progress(cell);
        bool pending = progress.HasValue;
        string? status = progress switch
        {
            null => null,
            FertilizerProgress.Delivering => "Wildfire.Fertilizer.Delivering",
            FertilizerProgress.Detour => "Wildfire.Fertilizer.Detour",
            _ when reading.Tainted => "Wildfire.Fertilizer.WaitClean",
            _ when _orders.Orders.Maintained(cell) && reading.Strength > 0 =>
                _planting.IsResourceAt(_plant!.CoordinatesAtBaseZ)
                    ? "Wildfire.Fertilizer.Maintained"
                    : "Wildfire.Fertilizer.NoPlanting",
            _ when _plant!.GetComponent<Growable>()?.GrowthInProgress != true => "Wildfire.Fertilizer.WaitGrowth",
            FertilizerProgress.Blocked => "Wildfire.Fertilizer.Blocked",
            _ => _orders.Orders.Maintained(cell) ? "Wildfire.Fertilizer.Due" : "Wildfire.Fertilizer.Pending"
        };
        if (_status != status && status is not null) _delivery.text = _loc.T(status);
        _status = status;
        _root.style.display = pending || reading.Strength > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _pending.style.display = pending ? DisplayStyle.Flex : DisplayStyle.None;
        _soil.style.display = reading.Strength > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (_shown == reading) return;
        _shown = reading;
        if (reading.Strength == 0) return;
        _soil.text = reading.Tainted
            ? _loc.T("Wildfire.Fertilizer.Tainted", reading.Strength, TimberbornAshFieldService.MaxStrength)
            : _loc.T("Wildfire.Fertilizer.Soil", reading.Strength, TimberbornAshFieldService.MaxStrength,
                reading.BonusPercent.ToString("0.#"));
    }

    private bool TryCell(out int cell)
    {
        cell = -1;
        if (_plant is null || !_plant || !_plant.Positioned || _plant.IsPreview ||
            _runtime.InitializedGrid is not { } grid) return false;
        var p = _plant.CoordinatesAtBaseZ;
        if ((uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth) return false;
        cell = grid.ToIndex(p.x, p.y, p.z);
        return true;
    }

    private void Cancel()
    {
        if (TryCell(out int cell) && _orders.HasFertilizeDesignation(cell)) _orders.RemoveFertilizeDesignation(cell);
        UpdateFragment();
    }
}
