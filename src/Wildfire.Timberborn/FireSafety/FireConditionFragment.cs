using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using UnityEngine;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Only the selected entity needs a reading. Reuse it until the next settled fire step.</summary>
public sealed class FireConditionFragment : IEntityPanelFragment
{
    private readonly TimberbornFireRuntime _runtime;
    private VisualElement _panel = null!, _fill = null!;
    private Label _fuel = null!, _label = null!;
    private readonly ILoc _loc;
    private EntityComponent? _entity;
    private BlockObject? _block;
    private bool _plant;
    private long _revision;

    public FireConditionFragment(TimberbornFireRuntime runtime, ILoc loc)
    { _runtime = runtime; _loc = loc; }

    public VisualElement InitializeFragment()
    {
        _panel = FirePanel.Section("WildfireFireCondition");
        _label = FirePanel.Text();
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
        _panel.Add(_fuel);
        _panel.Add(track);
        _panel.Add(_label);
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
        UpdateFragment();
    }

    public void ClearFragment()
    {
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
        if (_revision == _runtime.FireObservationRevision) return;
        _revision = _runtime.FireObservationRevision;
        var reading = _runtime.ReadSelectedFireCondition(_entity.EntityId, _block);
        if (reading.StatusKey(_plant) is not { } key)
        {
            _panel.style.display = DisplayStyle.None;
            return;
        }
        _fuel.text = _loc.T("Wildfire.Condition.Fuel", reading.Fuel, reading.Capacity);
        _fill.style.width = Length.Percent(100f * reading.Fuel / reading.Capacity);
        _label.text = _loc.T(key);
        _panel.style.display = DisplayStyle.Flex;
    }
}
