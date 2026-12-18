using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Gathering;
using Timberborn.Localization;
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
    private readonly NativeResourceCoordinator _resources;
    private readonly TimberbornFireRuntime _runtime;
    private readonly ResourceMarker _marker;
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

    private readonly record struct FlagReading(int Fertile, int Tainted, int Reserved,
        WildfireAshQuality Priority, bool PlantsFirst, AshSurvey? Ground);

    public AshHarvestFragment(ILoc loc, NativeResourceCoordinator resources, TimberbornFireRuntime runtime,
        ResourceMarker marker)
    {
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
            _priority = entity.GetComponent<GatherablePrioritizer>();
            _center = TimberbornFertileAshFieldWorkplaceBehavior.Center(entity.GetComponent<BlockObject>());
        }
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _executor = null;
        _output = null;
        _priority = null;
        _center = null;
        _previous = null;
        _marker.Clear();
        _shown = null;
        _workerKey = null;
        _next = 0;
        _root.style.display = _clean.style.display = _tainted.style.display = _info.style.display = DisplayStyle.None;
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
        if (!_executor || _executor!.Phase == AshHarvestPhase.Idle)
        {
            _root.style.display = DisplayStyle.None;
            return;
        }
        _root.style.display = DisplayStyle.Flex;
        string key = _resources.IsIndeterminate ? "Wildfire.Resources.Recovery" : _executor.StatusKey;
        if (_workerKey != key) _status.text = _loc.T(key);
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

        var (priority, plantsFirst) = _priority ? AshHarvestGoods.Order(_priority!) : default;
        int reserved = inventory.ReservedCapacity(TimberbornAshFieldService.FertileAshGoodId) +
            inventory.ReservedCapacity(AshHarvestGoods.Contaminated);
        var reading = new FlagReading(inventory.AmountInStock(TimberbornAshFieldService.FertileAshGoodId),
            inventory.AmountInStock(AshHarvestGoods.Contaminated), reserved, priority, plantsFirst,
            _center is { } center ? _runtime.SurveyAsh(center, _previous) : null);
        if (reading.Ground is not { Located: true }) _marker.Clear();
        if (_shown == reading) return;
        _shown = reading;

        int stock = reading.Fertile + reading.Tainted;
        var ground = reading.Ground.GetValueOrDefault();
        bool nearby = ground.Fertile + ground.Tainted > 0;
        bool selected = priority != WildfireAshQuality.None;
        bool collecting = selected || stock > 0 || reserved > 0 || nearby;
        _root.style.display = collecting || ground.Protected > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (!collecting)
        {
            // Fertilizer alone needs one explanation, without a storage
            // warning or a locator for a tile that cannot be harvested.
            _clean.style.display = _tainted.style.display = _info.style.display = DisplayStyle.None;
            if (ground.Protected > 0) _status.text = _loc.T("Wildfire.Ash.Protected", ground.Protected);
            return;
        }

        _status.text = _loc.T("Wildfire.Ash.Stored", stock, FertileAshOutput.Capacity) + "\n" +
            _loc.T("Wildfire.Ash.Grades", reading.Fertile, reading.Tainted);
        if (reserved > 0) _status.text += "\n" + _loc.T("Wildfire.Ash.Reserved", reserved);
        if (stock >= FertileAshOutput.Capacity) _status.text += "\n" + _loc.T("Wildfire.Ash.Full");
        ShowDeposit(_clean, ground.MoreFertile ? "Wildfire.Ash.NextFertile" : "Wildfire.Ash.FindFertile", ground.Fertile);
        ShowDeposit(_tainted, ground.MoreTainted ? "Wildfire.Ash.NextTainted" : "Wildfire.Ash.FindTainted", ground.Tainted);
        _info.style.display = DisplayStyle.Flex;
        string rangeKey = priority switch
        {
            WildfireAshQuality.Fertile when ground.Fertile == 0 => "Wildfire.Ash.NoFertile",
            WildfireAshQuality.Tainted when ground.Tainted == 0 => "Wildfire.Ash.NoTainted",
            _ => nearby ? "Wildfire.Ash.Range" : "Wildfire.Ash.Empty",
        };
        _info.text = reading.Ground.HasValue ? _loc.T(rangeKey, AshGatheringArea.Radius) : _loc.T("Wildfire.Ash.Unavailable");
        if (ground.Protected > 0) _info.text += "\n" + _loc.T("Wildfire.Ash.Protected", ground.Protected);
        if (nearby && !selected)
            _info.text += "\n" + _loc.T(plantsFirst ? "Wildfire.Ash.PlantsFirst" : "Wildfire.Ash.Choose");
    }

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
