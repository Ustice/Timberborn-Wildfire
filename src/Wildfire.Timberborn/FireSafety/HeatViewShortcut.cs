using Timberborn.InputSystemUI;
using Timberborn.KeyBindingSystem;
using Timberborn.KeyBindingSystemUI;
using Timberborn.TooltipSystem;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

// Use the same input processor and live binding label as Hide water.
public sealed class HeatViewShortcut
{
    private readonly BindableToggleFactory _toggles;
    private readonly KeyBindingRegistry _keys;
    private readonly KeyBindingTooltipFactory _labels;
    private readonly ITooltipRegistrar _tips;

    public HeatViewShortcut(BindableToggleFactory toggles, KeyBindingRegistry keys,
        KeyBindingTooltipFactory labels, ITooltipRegistrar tips)
    {
        _toggles = toggles;
        _keys = keys;
        _labels = labels;
        _tips = tips;
    }

    internal BindableToggle? Connect(VisualElement root, Toggle toggle, Action<bool> show) =>
        Connect(root, toggle, "WildfireToggleHeatView", "Wildfire.HeatView.Show", "Wildfire.HeatView.Hide", show);

    internal BindableToggle? ConnectFade(VisualElement root, Toggle toggle, Action<bool> fade) =>
        Connect(root, toggle, "WildfireFadeFireEffects", "Wildfire.Effects.Fade", "Wildfire.Effects.Restore", fade);

    private BindableToggle? Connect(VisualElement root, Toggle toggle, string binding, string off, string on, Action<bool> show)
    {
        string ActionLabel() => toggle.value ? on : off;

        // A partial manual update can omit the blueprint. Looking up a
        // missing ID from ProcessInput would throw on every frame.
        if (!_keys.KeyBindings.Any(key => key.Id == binding))
        {
            _tips.RegisterLocalizable(root, ActionLabel);
            toggle.RegisterValueChangedCallback(change => show(change.newValue));
            return null;
        }

        _tips.RegisterUpdatable(root, () => _labels.Create(ActionLabel(), binding, null));
        return _toggles.CreateAndBind(toggle, binding, show, () => toggle.value);
    }
}
