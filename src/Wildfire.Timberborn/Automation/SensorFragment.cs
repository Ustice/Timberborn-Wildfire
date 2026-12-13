using Timberborn.AutomationBuildings;
using Timberborn.AutomationBuildingsUI;
using Timberborn.BaseComponentSystem;
using Timberborn.CoreUI;
using Timberborn.DropdownSystem;
using Timberborn.EntityPanelSystem;
using Timberborn.Localization;
using UnityEngine.UIElements;

namespace Wildfire.Timberborn.Automation;

public sealed class SensorFragment : IEntityPanelFragment
{
    private readonly VisualElementLoader _views;
    private readonly NumericComparisonModeDropdownFactory _comparisons;
    private readonly DropdownItemsSetter _items;
    private readonly ILoc _loc;

    public SensorFragment(VisualElementLoader views, NumericComparisonModeDropdownFactory comparisons,
        DropdownItemsSetter items, ILoc loc, EnumDropdownProviderFactory dropdowns)
    {
        _dropdowns = dropdowns;
        _views = views;
        _comparisons = comparisons;
        _items = items;
        _loc = loc;
    }

    private FieldSensor? _sensor;
    private readonly EnumDropdownProviderFactory _dropdowns;
    private Dropdown _metric = null!;
    private EnumDropdownProvider<AirMetric> _metrics = null!;
    private VisualElement _panel = null!;
    private Label _measurement = null!, _threshold = null!;
    private PreciseSlider _slider = null!;
    private Dropdown _mode = null!;
    private NumericComparisonMode _lastComparison;
    private AirMetric _lastMetric;
    private HeatScope _lastScope;
    private EnumDropdownProvider<HeatScope> _scopes = null!;
    private EnumDropdownProvider<NumericComparisonMode> _options = null!;

    public VisualElement InitializeFragment()
    {
        _panel = _views.LoadVisualElement("Game/EntityPanel/WaterSensorFragment");
        // Both native templates call their dropdown "Mode". Resolve the
        // comparison before inserting the source selector.
        _mode = _panel.Q<Dropdown>("Mode");
        // Use the same signal selector as the native Power Meter alongside
        // the water instrument's threshold and comparison controls.
        _metric = _views.LoadVisualElement("Game/EntityPanel/PowerMeterFragment").Q<Dropdown>("Mode");
        _panel.Insert(0, _metric);
        _metrics = _dropdowns.CreateLocalized<AirMetric>(
            () => (_sensor as AirQualitySensor)?.Metric ?? AirMetric.Smoke,
            metric => (_sensor as AirQualitySensor)?.SelectMetric(metric), "Wildfire.AirQualitySensor.");
        _scopes = _dropdowns.CreateLocalized<HeatScope>(
            () => (_sensor as HeatSensor)?.Scope ?? HeatScope.Exposed,
            scope => (_sensor as HeatSensor)?.SelectScope(scope), "Wildfire.HeatSensor.");
        _measurement = _panel.Q<Label>("Measurement");
        _threshold = _panel.Q<Label>("ThresholdLabel");
        _options = _comparisons.Create(() => _sensor?.Mode ?? NumericComparisonMode.GreaterOrEqual, mode => _sensor?.Configure(mode, _sensor.Threshold));
        _slider = _panel.Q<PreciseSlider>("ThresholdSlider");
        _slider.SetStepWithoutNotify(1f);
        _slider.SetValueChangedCallback(value => _sensor?.Configure(_sensor.Mode, (int)Math.Round(value)));
        ClearFragment();
        return _panel;
    }

    public void ShowFragment(BaseComponent entity)
    {
        ClearFragment();
        _sensor = entity.GetComponent<FieldSensor>();
        if (_sensor is null) return;
        if (_sensor is AirQualitySensor air)
        {
            _metric.name = "AirMetric";
            _items.SetItems(_metric, _metrics);
            _lastMetric = air.Metric;
        }
        else if (_sensor is HeatSensor heat)
        {
            _metric.name = "HeatScope";
            _items.SetItems(_metric, _scopes);
            _lastScope = heat.Scope;
        }
        _lastComparison = _sensor.Mode;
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
        // Duplicating settings can change a value without opening its dropdown.
        if (_sensor.Mode != _lastComparison)
        {
            _mode.UpdateSelectedValue();
            _lastComparison = _sensor.Mode;
        }
        if (_sensor is AirQualitySensor air && air.Metric != _lastMetric)
        {
            _metric.UpdateSelectedValue();
            _lastMetric = air.Metric;
        }
        if (_sensor is HeatSensor heat && heat.Scope != _lastScope)
        {
            _metric.UpdateSelectedValue();
            _lastScope = heat.Scope;
        }
        _measurement.text = _sensor switch
        {
            AirQualitySensor { Readings: { } pair } => _loc.T("Wildfire.AirQualitySensor.Readings", pair.Smoke, pair.Contamination),
            { Measurement: int value } => _loc.T("Automation.Measurement", value),
            _ => _loc.T("Wildfire.HeatSensor.Offline")
        };
        _threshold.text = _loc.T("Automation.Threshold", _sensor.Threshold);
        _slider.UpdateValuesWithoutNotify(_sensor.Threshold, 0, _sensor.Maximum);
        _slider.SetMarker(_sensor.Measurement ?? 0);
    }
}
