using Timberborn.InputSystemUI;
using Timberborn.KeyBindingSystem;
using Timberborn.KeyBindingSystemUI;
using Timberborn.TooltipSystem;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.FireSafety;

// Use the same input processor and live binding label as Hide water.
public sealed class HeatViewShortcut
{
    private const string Binding = "WildfireToggleHeatView";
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

    internal BindableToggle? Connect(VisualElement root, Toggle toggle, Action<bool> show)
    {
        string ActionLabel() => toggle.value ? "Wildfire.HeatView.Hide" : "Wildfire.HeatView.Show";

        // A partial manual update can omit the blueprint. Looking up a
        // missing ID from ProcessInput would throw on every frame.
        if (!_keys.KeyBindings.Any(key => key.Id == Binding))
        {
            _tips.RegisterLocalizable(root, ActionLabel);
            toggle.RegisterValueChangedCallback(change => show(change.newValue));
            return null;
        }

        _tips.RegisterUpdatable(root, () => _labels.Create(ActionLabel(), Binding, null));
        return _toggles.CreateAndBind(toggle, Binding, show, () => toggle.value);
    }
}
