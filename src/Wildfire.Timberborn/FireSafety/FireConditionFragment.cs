using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.RecoveredGoodSystem;
using Timberborn.Stockpiles;
using Timberborn.TooltipSystem;
using Timberborn.Workshops;
using Wildfire.Timberborn.Ignition;
using Wildfire.Timberborn.Woodland;
using UnityEngine;
using UnityEngine.UIElements;
using StockBar = Timberborn.CoreUI.ProgressBar;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Only the selected entity needs a reading. Reuse it until the next settled fire step.</summary>
public sealed class FireConditionFragment : IEntityPanelFragment
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornNaturalIgnition _ignition;
    private NaturalIgnitionSource? _source;
    private WoodlandPlant? _woodland;
    private Label _care = null!;
    private bool _paused;
    private readonly SelectedStockWarnings _stock = new();
    private readonly ITooltipRegistrar _tips;
    private readonly WorkshopStockHints _workshop;
    private StockBar? _stockBar;
    private bool _onStockBar;
    private string _stockHint = string.Empty;
    private Label _warning = null!;
    private bool _hasCondition;
    private VisualElement _panel = null!, _fill = null!, _gauge = null!;
    private Label _fuel = null!, _label = null!, _spark = null!;
    private readonly ILoc _loc;
    private EntityComponent? _entity;
    private BlockObject? _block;
    private bool _plant, _brush;
    private long _revision;

    public FireConditionFragment(TimberbornFireRuntime runtime, ILoc loc, TimberbornNaturalIgnition ignition,
        ITooltipRegistrar tips)
    { _runtime = runtime; _loc = loc; _ignition = ignition; _tips = tips; _workshop = new(loc, tips, runtime); }

    public VisualElement InitializeFragment()
    {
        _panel = FirePanel.Section("WildfireFireCondition");
        _label = FirePanel.Text();
        _spark = FirePanel.Text();
        _care = FirePanel.Text("WildfireWoodland");
        _care.pickingMode = PickingMode.Position;
        _tips.Register(_care, () => _loc.T("Wildfire.Woodland.Help"));
        _warning = FirePanel.Text();
        _warning.pickingMode = PickingMode.Position;
        _tips.RegisterUpdatable(_warning, () => _stockHint);
        _warning.style.color = (Color)new Color32(255, 188, 108, 255);
        _fuel = FirePanel.Text();
        _fuel.style.color = (Color)new Color32(239, 190, 106, 255);
        var track = new VisualElement();
        track.style.height = 4;
        track.style.marginTop = track.style.marginBottom = 4;
        track.style.backgroundColor = (Color)new Color32(15, 31, 32, 255);
        _fill = new VisualElement();
        _fill.style.height = Length.Percent(100);
        _fill.style.backgroundColor = (Color)new Color32(220, 161, 78, 255);
        track.Add(_fill);
        _gauge = new VisualElement();
        _gauge.Add(_fuel);
        _gauge.Add(track);
        _panel.Add(_gauge);
        _panel.Add(_label);
        _panel.Add(_spark);
        _panel.Add(_care);
        _panel.Add(_warning);
        ClearFragment();
        return _panel;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _plant = entity.GetComponent<LivingNaturalResource>();
        var owner = entity.GetComponent<EntityComponent>();
        _brush = owner && BrushRemoval.IsObstacle(owner);
        if (!_plant && !_brush && !entity.GetComponent<Building>() && !entity.GetComponent<RecoveredGoodStack>()) return;
        _entity = owner;
        _block = entity.GetComponent<BlockObject>();
        if (!_plant && !_brush && _entity)
        {
            _stock.Watch(_entity);
            _onStockBar = entity.GetComponent<Stockpile>() && BindStockBar();
        }
        _source = entity.GetComponent<NaturalIgnitionSource>();
        _woodland = _plant ? entity.GetComponent<WoodlandPlant>() : null;
        UpdateFragment();
        // Later fragments may still be building their rows during ShowFragment.
        if (!_onStockBar) _workshop.Watch(entity.GetComponent<Manufactory>());
    }

    // The native stockpile fragment shares one bar across selections. Keep the
    // inline warning for loose goods and alternate panel layouts.
    private bool BindStockBar()
    {
        if (_stockBar is not null) return true;
        foreach (var fragment in _panel.parent.Children())
        {
            if (fragment.Q<Label>("CapacityAmount") is null || fragment.Q<Label>("CapacityLimit") is null)
                continue;
            var bar = fragment.Q<StockBar>("ProgressBar");
            if (bar is null) continue;
            _stockBar = bar;
            _tips.RegisterUpdatable(bar, () => _onStockBar && _runtime.FireResponseEnabled ? _stockHint : string.Empty);
            return true;
        }
        return false;
    }

    public void ClearFragment()
    {
        _stock.Clear();
        _workshop.Clear();
        _stockHint = string.Empty;
        _onStockBar = false;
        _hasCondition = false;
        _warning.text = string.Empty;
        _warning.style.display = DisplayStyle.None;
        _source = null;
        _woodland = null;
        _block = null;
        _entity = null;
        _revision = -1;
        _panel.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_entity is null) return;
        if (!_entity || _entity.Deleted || _block is null || !_block || !_block.Positioned)
        { ClearFragment(); return; }
        if (!_runtime.FireResponseEnabled)
        {
            _panel.style.display = DisplayStyle.None;
            _revision = -1;
            return;
        }
        bool paused = _source?.Paused == true;
        bool fieldChanged = _revision != _runtime.FireObservationRevision || _paused != paused;
        if (!fieldChanged && !_stock.Dirty && !_workshop.Pending) return;
        if (_stock.Dirty || _workshop.Pending)
        {
            var warnings = _stock.Read();
            _workshop.Refresh(_panel.parent);
            if (!_onStockBar)
                warnings = warnings.Where(w => !_workshop.Show(w, Describe(w))).ToArray();
            _stockHint = string.Join("\n", warnings.Select(Describe));
            if (!_onStockBar)
            {
                _warning.text = string.Join(" · ", warnings.Select(w => _loc.T(w.Key + ".Short")).Distinct());
                _warning.style.display = warnings.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
        if (fieldChanged) UpdateCondition(_entity, _block, paused);
        _panel.style.display = _hasCondition || _warning.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void UpdateCondition(EntityComponent entity, BlockObject block, bool paused)
    {
        _paused = paused;
        _revision = _runtime.FireObservationRevision;
        var reading = _runtime.ReadSelectedFireCondition(entity.EntityId, block);
        string? status = reading.StatusKey(_plant || _brush);
        if (_brush && status == "Wildfire.Condition.Dry") status = "Wildfire.Condition.DryBrush";
        string? spark = reading.SparkKey(_source is null ? null : _ignition.ReadSelectedSource(_source));
        _hasCondition = status is not null || spark is not null;
        bool showFuel = status is not null && !reading.IncludesStock;
        _gauge.style.display = showFuel ? DisplayStyle.Flex : DisplayStyle.None;
        if (showFuel)
        {
            _fuel.text = _loc.T("Wildfire.Condition.Fuel", reading.Fuel, reading.Capacity);
            _fill.style.width = Length.Percent(100f * reading.Fuel / reading.Capacity);
        }
        bool redundant = status == "Wildfire.Condition.Dry" && spark is not null ||
            status == "Wildfire.Condition.Wet" && spark == "Wildfire.Spark.Wet";
        ShowLine(_label, redundant ? null : status);
        ShowLine(_spark, spark);
        bool tended = _woodland is { Alive: true, Provider: not TendedBy.None };
        _care.style.display = tended ? DisplayStyle.Flex : DisplayStyle.None;
        if (tended)
        {
            string crew = _loc.T("Wildfire.Woodland." + _woodland!.Provider);
            _care.text = _loc.T(_woodland.Managed ? "Wildfire.Woodland.Managed" : "Wildfire.Woodland.Tending", crew);
        }
    }

    private string Describe(StockWarning warning)
    {
        string name = warning.Amount == 1 ? "DisplayName" : "PluralDisplayName";
        return _loc.T(warning.Key, warning.Amount, _loc.T($"Good.{warning.GoodId}.{name}"));
    }

    private void ShowLine(Label label, string? key)
    {
        label.style.display = key is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (key is not null) label.text = _loc.T(key);
    }
}
