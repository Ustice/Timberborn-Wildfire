using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.Planting;
using Timberborn.Growing;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.Fertilizer;

/// <summary>Only the selected workplace reads local orders and unreserved district stock.</summary>
public sealed class FertilizerWorkplaceFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly TimberbornFertilizeDesignationService _designations;
    private readonly TimberbornFireRuntime _runtime;
    private readonly IBlockService _blocks;
    private readonly PlantingService _planting;

    public FertilizerWorkplaceFragment(ILoc loc, TimberbornFertilizeDesignationService designations,
        TimberbornFireRuntime runtime, IBlockService blocks, PlantingService planting)
    {
        _loc = loc;
        _designations = designations;
        _runtime = runtime;
        _blocks = blocks;
        _planting = planting;
    }

    private PlanterBuilding? _planter;
    private Label _orders = null!, _supply = null!;
    private VisualElement _root = null!;
    private float _nextRefresh;
    private FertilizerSummary? _shown;

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireFertilizerWorkplace");
        _orders = FirePanel.Text();
        _supply = FirePanel.Text();
        _root.Add(_orders);
        _root.Add(_supply);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _planter = entity.GetComponent<PlanterBuilding>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _planter = null;
        _shown = null;
        _nextRefresh = 0;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (!_planter || Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + .35f;
        var next = Read(_planter!);
        if (next == _shown) return;
        _shown = next;
        _root.style.display = next is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (next is not { } summary) return;
        _orders.text = _loc.T("Wildfire.Fertilizer.InRange", summary.Total, summary.Due, summary.Delivering);
        _supply.text = summary.Stock switch
        {
            null => _loc.T("Wildfire.Fertilizer.NoDistrict"),
            0 when summary.Blocked => _loc.T("Wildfire.Fertilizer.BlockedSupply"),
            0 when summary.Due > 0 => _loc.T("Wildfire.Fertilizer.NoSupply"),
            int n => _loc.T("Wildfire.Fertilizer.Available", n.ToString())
        };
    }

    private FertilizerSummary? Read(PlanterBuilding planter)
    {
        if (_designations.FertilizeDesignationCount == 0 || !_runtime.IsWildfireEnabled() ||
            _runtime.InitializedGrid is not { } grid ||
            planter.GetComponent<FertilizerDesignationWorkplaceBehavior>() is not { } work) return null;
        var plots = work.LocalPlots(grid);
        int count = 0, trips = 0, due = 0;
        for (int i = 0; i < plots.Count; i++)
        {
            int cell = plots[i];
            var (x, y, z) = grid.FromIndex(cell);
            var point = new Vector3Int(x, y, z);
            var plant = _blocks.GetBottomObjectComponentAt<Plantable>(point);
            string? species = plant?.GetComponent<PlantableSpec>()?.TemplateName ?? _planting.GetResourceAt(point);
            if (species is null || !planter.CanPlant(species)) continue;
            count++;
            if (_designations.Orders.Progress(cell) is FertilizerProgress.Delivering or FertilizerProgress.Detour) trips++;
            else if ((plant is null || plant.GetComponent<Growable>()?.GrowthInProgress == true) &&
                _runtime.CanAcceptFertileAsh(cell, _designations.Orders.Limit(cell))) due++;
        }
        if (count == 0) return null;
        var district = planter.GetComponent<DistrictBuilding>()?.District;
        var inventories = district?.GetComponent<DistrictInventoryRegistry>();
        if (inventories is null) return new(count, due, trips, null, false);
        int stock = 0;
        bool blocked = false;
        foreach (var inventory in inventories.Inventories)
        {
            var supply = FertilizerSatchelStock.Supply(inventory);
            stock += supply.Available;
            blocked |= supply.Blocked;
        }
        return new(count, due, trips, stock, blocked);
    }

    private readonly record struct FertilizerSummary(int Total, int Due, int Delivering, int? Stock, bool Blocked);
}
