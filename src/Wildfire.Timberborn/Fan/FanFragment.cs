using Timberborn.BaseComponentSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using Timberborn.TooltipSystem;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Fan;

public sealed class FanFragment : IEntityPanelFragment
{
    private readonly ILoc _loc;
    private readonly ITooltipRegistrar _tips;

    public FanFragment(ILoc loc, ITooltipRegistrar tips)
    {
        _loc = loc;
        _tips = tips;
    }

    private SmokeFan? _fan;
    private VisualElement _root = null!;
    private Toggle _updraft = null!;

    public VisualElement InitializeFragment()
    {
        _root = FirePanel.Section("WildfireFan");
        _updraft = FirePanel.AddToggle(_root, _loc, "Wildfire.SmokeFan.Updraft");
        _updraft.RegisterValueChangedCallback(change =>
        {
            if (_fan is not null) _fan.Updraft = change.newValue;
        });
        _tips.Register(_updraft, () => _loc.T("Wildfire.SmokeFan.UpdraftHelp"));
        ClearFragment();
        return _root;
    }

    public void ShowFragment(BaseComponent entity)
    {
        _fan = entity.GetComponent<SmokeFan>();
        _root.style.display = _fan is null ? DisplayStyle.None : DisplayStyle.Flex;
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _fan = null;
        _root.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_fan is not null && _updraft.value != _fan.Updraft)
            _updraft.SetValueWithoutNotify(_fan.Updraft);
    }
}
