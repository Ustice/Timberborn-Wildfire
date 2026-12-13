using Timberborn.AutomationBuildings;
using Timberborn.AutomationBuildingsUI;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.DropdownSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.Automation;

public sealed class HeatSensorFragment : IEntityPanelFragment
{
    private readonly VisualElementLoader _views;
    private readonly NumericComparisonModeDropdownFactory _comparisons;
    private readonly DropdownItemsSetter _items;
    private readonly ILoc _loc;

    public HeatSensorFragment(VisualElementLoader views, NumericComparisonModeDropdownFactory comparisons,
        DropdownItemsSetter items, ILoc loc)
    {
        _views = views;
        _comparisons = comparisons;
        _items = items;
        _loc = loc;
    }

    private HeatSensor? _sensor;
    private VisualElement _panel = null!;
    private Label _measurement = null!, _threshold = null!;
    private PreciseSlider _slider = null!;
    private Dropdown _mode = null!;
    private EnumDropdownProvider<NumericComparisonMode> _options = null!;

    public VisualElement InitializeFragment()
    {
        _panel = _views.LoadVisualElement("Game/EntityPanel/WaterSensorFragment");
        _measurement = _panel.Q<Label>("Measurement");
        _threshold = _panel.Q<Label>("ThresholdLabel");
        _mode = _panel.Q<Dropdown>("Mode");
        _options = _comparisons.Create(() => _sensor!.Mode, mode => _sensor?.Configure(mode, _sensor.Threshold));
        _slider = _panel.Q<PreciseSlider>("ThresholdSlider");
        _slider.SetStepWithoutNotify(1f);
        _slider.SetValueChangedCallback(value => _sensor?.Configure(_sensor.Mode, (int)Math.Round(value)));
        ClearFragment();
        return _panel;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _sensor = entity.GetComponent<HeatSensor>();
        if (_sensor is null) return;
        _items.SetItems(_mode, _options);
        _panel.style.display = DisplayStyle.Flex;
        UpdateFragment();
    }

    public void ClearFragment()
    {
        _sensor = null;
        _panel.style.display = DisplayStyle.None;
    }

    public void UpdateFragment()
    {
        if (_sensor is null) return;
        _measurement.text = _sensor.Measurement is int value
            ? _loc.T("Automation.Measurement", value) : _loc.T("Wildfire.HeatSensor.Offline");
        _threshold.text = _loc.T("Automation.Threshold", _sensor.Threshold);
        _slider.UpdateValuesWithoutNotify(_sensor.Threshold, 0, LocalReadings.MaximumHeat);
        _slider.SetMarker(_sensor.Measurement ?? 0);
    }
}
