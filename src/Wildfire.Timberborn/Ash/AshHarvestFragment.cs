using Timberborn.BuildingsNavigation;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Gathering;
using Timberborn.InventorySystemUI;
using Timberborn.Localization;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

/// <summary>Show the worker's current trip or the selected flag's stock and nearby deposits.</summary>
public sealed class AshHarvestFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly AshStockRows _stock;
    private readonly NativeResourceCoordinator _resources;
    private readonly TimberbornFireRuntime _runtime;
    private readonly ResourceMarker _marker;
    private readonly ITooltipRegistrar _tips;
    private VisualElement _root = null!;
    private Label _status = null!, _info = null!;
    private Button _clean = null!, _tainted = null!;
    private AshHarvestExecutor? _executor;
    private FertileAshOutput? _output;
    private GatherablePrioritizer? _priority;
    private Vector3Int? _center;
    private float _next;
    private FlagReading? _shown;
    private NearbyAsh? _previous;
    private string? _workerKey;

    private readonly record struct FlagReading(int Fertile, int Tainted, int IncomingFertile, int IncomingTainted,
        GatheringPriority Priority, AshSurvey? Ground)
    {
        internal int Stock => Fertile + Tainted;
        internal bool Full => Stock >= FertileAshOutput.Capacity;

        // The order controls the next pickup, never what haulers must move.
        internal string StorageKey => !Full ? "Wildfire.Ash.Stored" :
            Fertile == 0 ? "Wildfire.Ash.FullTainted" :
            Tainted == 0 ? "Wildfire.Ash.FullFertile" : "Wildfire.Ash.Full";
    }

    public AshHarvestFragment(ILoc loc, NativeResourceCoordinator resources, TimberbornFireRuntime runtime,
        ResourceMarker marker, ITooltipRegistrar tips, InformationalRowsFactory rows)
    {
        _stock = new AshStockRows(rows);
        _tips = tips;
        _loc = loc;
        _resources = resources;
        _runtime = runtime;
        _marker = marker;
    }

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireAshHarvest");
        _status = FirePanel.Text();
        _info = FirePanel.Text();
        _clean = FirePanel.ActionButton(string.Empty, () => Focus(WildfireAshQuality.Fertile));
        _tainted = FirePanel.ActionButton(string.Empty, () => Focus(WildfireAshQuality.Tainted));
        _status.pickingMode = PickingMode.Position;
        _tips.Register(_status, StorageTip);
        _tips.Register(_clean, RangeTip);
        _tips.Register(_tainted, RangeTip);
        _root.Add(_status);
        _root.Add(_clean);
        _root.Add(_tainted);
        _root.Add(_info);
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _executor = entity.GetComponent<AshHarvestExecutor>();
        _output = entity.GetComponent<FertileAshOutput>();
        if (_output)
        {
            _stock.Attach(_root.parent, _output!.Inventory);
            _priority = entity.GetComponent<GatherablePrioritizer>();
            _center = GathererFootprint.Center(entity.GetComponent<BlockObject>());
        }
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _stock.Clear();
        _executor = null;
        _output = null;
        _priority = null;
        _center = null;
        _previous = null;
        _marker.Clear();
        _shown = null;
        _workerKey = null;
        _next = 0;
        _status.style.display = _root.style.display = _clean.style.display = _tainted.style.display = _info.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_output)
        {
            if (Time.unscaledTime >= _next) UpdateFlag();
            _marker.Track();
            return;
        }
        _marker.Clear();
        // Gathered ash already appears in Timberborn’s cargo row. Only a stalled
        // deposit or an uncertain transfer needs a second line.
        if (!_executor || _executor!.Phase == AshHarvestPhase.Idle ||
            (!_resources.IsIndeterminate && _executor.Phase != AshHarvestPhase.HoldingForDeposit))
        {
            _root.style.display = DisplayStyle.None;
            return;
        }
        _root.style.display = DisplayStyle.Flex;
        string key = _resources.IsIndeterminate ? "Wildfire.Resources.Recovery" : _executor.StatusKey;
        _info.style.display = DisplayStyle.Flex;
        if (_workerKey != key) _info.text = _loc.T(key);
        _workerKey = key;
    }

    private void UpdateFlag()
    {
        _next = Time.unscaledTime + .5f;
        if (_output!.Inventory is not { Enabled: true } inventory)
        {
            _root.style.display = DisplayStyle.None;
            _shown = null;
            _marker.Clear();
            return;
        }

        // Older saves may contain ash at a Tapper’s Shack. Keep the goods
        // rows until haulers empty it, without advertising new pickups.
        if (!_output.Allowed.Any)
        {
            _stock.Refresh();
            return;
        }

        var priority = _priority ? AshHarvestGoods.Order(_priority!) : default;
        var reading = new FlagReading(inventory.AmountInStock(TimberbornAshFieldService.FertileAshGoodId),
            inventory.AmountInStock(AshHarvestGoods.Contaminated),
            inventory.ReservedCapacity(TimberbornAshFieldService.FertileAshGoodId),
            inventory.ReservedCapacity(AshHarvestGoods.Contaminated), priority,
            _center is { } center && _output.GetComponent<BuildingTerrainRange>() is { } range
                ? _runtime.SurveyAsh(center, range.GetRange(), _output.Allowed, _previous) : null);
        if (reading.Ground is not { Located: true }) _marker.Clear();
        if (_shown == reading) return;
        _shown = reading;
        _stock.Refresh();

        int reserved = reading.IncomingFertile + reading.IncomingTainted;
        var ground = reading.Ground.GetValueOrDefault();
        bool nearby = ground.Fertile + ground.Tainted > 0;
        bool selected = priority.AshGrade() != WildfireAshQuality.None;
        bool collecting = selected || reading.Stock > 0 || reserved > 0 || nearby;
        _root.style.display = collecting ? DisplayStyle.Flex : DisplayStyle.None;
        ShowDeposit(_clean, ground.MoreFertile ? "Wildfire.Ash.NextFertile" : "Wildfire.Ash.FindFertile", ground.Fertile);
        ShowDeposit(_tainted, ground.MoreTainted ? "Wildfire.Ash.NextTainted" : "Wildfire.Ash.FindTainted", ground.Tainted);
        if (!collecting) return;

        _status.style.display = DisplayStyle.Flex;
        _status.text = _loc.T(reading.StorageKey, reading.Stock, FertileAshOutput.Capacity);
        if (reserved > 0) _status.text += " · " + _loc.T("Wildfire.Ash.Reserved", reserved);
        string? warning = reading.Full ? null :
            reading.Ground is null ? "Wildfire.Ash.Unavailable" : priority switch
            {
                GatheringPriority.FertileAsh when ground.Fertile == 0 && reading.IncomingFertile == 0 => "Wildfire.Ash.NoFertile",
                GatheringPriority.ContaminatedAsh when ground.Tainted == 0 && reading.IncomingTainted == 0 => "Wildfire.Ash.NoTainted",
                _ => null,
            };
        _info.style.display = warning is null ? DisplayStyle.None : DisplayStyle.Flex;
        _info.text = warning is null ? string.Empty : _loc.T(warning);
    }

    internal string StorageTip()
    {
        if (_shown is not { } reading) return string.Empty;
        var grades = _loc.T("Wildfire.Ash.Grades", reading.Fertile, reading.Tainted);
        if (reading.Full) return grades + "\n" + _loc.T(reading.StorageKey + "Help");
        return reading.Priority switch
        {
            GatheringPriority.Balanced => grades + "\n" + _loc.T("Wildfire.Ash.Choose"),
            GatheringPriority.PlantsFirst => grades + "\n" + _loc.T("Wildfire.Ash.PlantsFirst"),
            _ => grades
        };
    }

    private string RangeTip() => _loc.T("Wildfire.Ash.Range");

    private void ShowDeposit(Button button, string key, int units)
    {
        button.style.display = units > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (units > 0) button.text = _loc.T(key, units);
    }

    private void Focus(WildfireAshQuality grade)
    {
        // A deposit may have washed away or been collected since the last repaint.
        if (!_output || _center is null || _runtime.InitializedGrid is not { } grid) return;
        UpdateFlag();
        if (_shown?.Ground is not { } survey) return;
        if (survey.Locate(grade) is not { } deposit) return;
        _previous = deposit;
        var (x, y, z) = grid.FromIndex(deposit.Index);
        var target = new Vector3(x + .5f, z, y + .5f);
        bool tainted = deposit.Contamination != 0;
        _marker.Show(target, "WildfireAshLocator",
            tainted ? "Sprites/Goods/ContaminatedAshIcon" : "Sprites/Goods/FertileAshIcon",
            tainted ? new Color32(214, 162, 250, 255) : new Color32(244, 207, 125, 255));
    }
}
