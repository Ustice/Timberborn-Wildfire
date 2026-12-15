using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Wildfire.Timberborn.Ignition;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Only the selected entity needs a reading. Reuse it until the next settled fire step.</summary>
public sealed class FireConditionFragment : IEntityPanelFragment
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornNaturalIgnition _ignition;
    private NaturalIgnitionSource? _source;
    private bool _paused;
    private VisualElement _panel = null!, _fill = null!, _gauge = null!;
    private Label _fuel = null!, _label = null!, _spark = null!;
    private readonly ILoc _loc;
    private EntityComponent? _entity;
    private BlockObject? _block;
    private bool _plant;
    private long _revision;

    public FireConditionFragment(TimberbornFireRuntime runtime, ILoc loc, TimberbornNaturalIgnition ignition)
    { _runtime = runtime; _loc = loc; _ignition = ignition; }

    public VisualElement InitializeFragment()
    {
        _panel = FirePanel.Section("WildfireFireCondition");
        _label = FirePanel.Text();
        _spark = FirePanel.Text();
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
        ClearFragment();
        return _panel;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _plant = entity.GetComponent<LivingNaturalResource>();
        if (!_plant && !entity.GetComponent<Building>()) return;
        _entity = entity.GetComponent<EntityComponent>();
        _block = entity.GetComponent<BlockObject>();
        _source = entity.GetComponent<NaturalIgnitionSource>();
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _source = null;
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
        if (_revision == _runtime.FireObservationRevision && _paused == paused) return;
        _paused = paused;
        _revision = _runtime.FireObservationRevision;
        var reading = _runtime.ReadSelectedFireCondition(_entity.EntityId, _block);
        string? status = reading.StatusKey(_plant);
        string? spark = reading.SparkKey(_source is null ? null : _ignition.ReadSelectedSource(_source));
        if (status is null && spark is null)
        {
            _panel.style.display = DisplayStyle.None;
            return;
        }
        // Stored goods can share the workshop's cell. The spark check is still
        // meaningful when we cannot attribute a fuel amount to the building.
        _gauge.style.display = status is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (status is not null)
        {
            _fuel.text = _loc.T("Wildfire.Condition.Fuel", reading.Fuel, reading.Capacity);
            _fill.style.width = Length.Percent(100f * reading.Fuel / reading.Capacity);
        }
        bool redundant = status == "Wildfire.Condition.Dry" && spark is not null ||
            status == "Wildfire.Condition.Wet" && spark == "Wildfire.Spark.Wet";
        ShowLine(_label, redundant ? null : status);
        ShowLine(_spark, spark);
        _panel.style.display = DisplayStyle.Flex;
    }

    private void ShowLine(Label label, string? key)
    {
        label.style.display = key is null ? DisplayStyle.None : DisplayStyle.Flex;
        if (key is not null) label.text = _loc.T(key);
    }
}
