using Timberborn.Localization;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Timberborn.FireSafety;

internal sealed class FieldLegend
{
    private readonly ILoc _loc;
    private readonly Action _onChanged;
    private readonly Button _findPeak;
    private readonly Button[] _tabs;
    private readonly Label _label = Text();
    private readonly WindIndicator _wind = new();
    private readonly Label _detail = Text();
    private readonly VisualElement _scale = new() { pickingMode = PickingMode.Ignore };
    private int? _peak;
    private int? _hiddenFire;

    internal VisualElement Root { get; } = FirePanel.Section("WildfireHeatLegend");
    internal FieldLayer Layer { get; private set; }

    internal FieldLegend(ILoc loc, Action findPeak, Action onChanged, VisualElement prevention)
    {
        _loc = loc;
        _onChanged = onChanged;
        Root.pickingMode = PickingMode.Ignore;
        Root.style.position = Position.Absolute;
        Root.style.top = 36; // Leave the native resources row visible.
        Root.style.left = Length.Percent(50);
        Root.style.translate = new Translate(Length.Percent(-50), 0, 0);
        Root.style.width = 320;
        var row = new VisualElement { pickingMode = PickingMode.Ignore };
        row.style.flexDirection = FlexDirection.Row;
        _tabs = new[] { Tab(FieldLayer.Heat), Tab(FieldLayer.Fire), Tab(FieldLayer.Smoke), Tab(FieldLayer.Contamination) };
        foreach (var tab in _tabs) row.Add(tab);
        row.style.marginBottom = 4;
        Root.Add(row);
        Root.Add(_label);
        _findPeak = FirePanel.ActionButton(string.Empty, findPeak);
        _findPeak.style.marginTop = _findPeak.style.marginBottom = 0;
        _findPeak.style.height = 24;
        Root.Add(_findPeak);
        _scale.style.flexDirection = FlexDirection.Row;
        _scale.style.marginTop = 4;
        Root.Add(_scale);
        Root.Add(_wind);
        Root.Add(prevention);
        _detail.style.marginTop = 4;
        Root.Add(_detail);
        SetLayer(FieldLayer.Heat);
    }

    private static Label Text()
    {
        var label = FirePanel.Text();
        label.pickingMode = PickingMode.Ignore;
        label.style.alignSelf = Align.Center;
        return label;
    }

    private Button Tab(FieldLayer layer)
    {
        var tab = FirePanel.ActionButton(_loc.T("Wildfire.HeatView." + layer), () => Select(layer));
        tab.name = "WildfireLayer" + layer;
        tab.style.flexGrow = 1;
        tab.style.marginTop = tab.style.marginBottom = 0;
        tab.style.height = 25;
        return tab;
    }

    internal void RegisterTips(ITooltipRegistrar tips)
    {
        tips.Register(_tabs[(int)FieldLayer.Heat], () => _loc.T("Wildfire.HeatView.HeatHelp"));
        tips.Register(_tabs[(int)FieldLayer.Fire], () => _loc.T("Wildfire.HeatView.FireHelp"));
        tips.Register(_tabs[(int)FieldLayer.Smoke], () => _loc.T("Wildfire.HeatView.SmokeHelp"));
        tips.Register(_tabs[(int)FieldLayer.Contamination], () => _loc.T("Wildfire.HeatView.ContaminationHelp"));
    }

    private void Select(FieldLayer layer)
    {
        if (layer == Layer) return;
        SetLayer(layer);
        _onChanged();
    }

    private void SetLayer(FieldLayer layer)
    {
        Layer = layer;
        int levels = layer == FieldLayer.Heat ? LocalReadings.MaximumHeat : LocalReadings.MaximumSmoke;
        Color accent = FieldTiles.ColorFor(layer, levels - 1);
        for (int i = 0; i < _tabs.Length; i++)
        {
            bool active = i == (int)layer;
            _tabs[i].style.backgroundColor = active ? accent : new Color(.07f, .27f, .25f);
            _tabs[i].style.color = active ? new Color(.08f, .14f, .14f) : new Color(.93f, .89f, .73f);
        }
        _scale.Clear();
        for (int value = 1; value <= levels; value++)
        {
            var step = new VisualElement { pickingMode = PickingMode.Ignore };
            step.style.flexGrow = 1;
            step.style.height = 6;
            step.style.backgroundColor = FieldTiles.ColorFor(layer, value);
            _scale.Add(step);
        }
        _detail.style.color = accent;
        ShowReading(null);
        Present(null);
    }

    internal void Present(int? peak, int? hiddenFire = null, string? unavailable = null)
    {
        bool available = peak > 0;
        _label.style.display = available ? DisplayStyle.None : DisplayStyle.Flex;
        _findPeak.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
        if (!peak.HasValue)
            _label.text = _loc.T(unavailable ?? "Wildfire.HeatView.Wait");
        else if (peak != _peak || hiddenFire != _hiddenFire)
        {
            string prefix = Layer == FieldLayer.Heat ? "Wildfire.HeatView." : $"Wildfire.HeatView.{Layer}";
            if (available) _findPeak.text = _loc.T(prefix + "Peak", peak.Value);
            else if (hiddenFire is int level) _label.text = _loc.T("Wildfire.HeatView.FireAbove", level);
            else _label.text = _loc.T(prefix + "Empty");
        }
        _peak = peak;
        _hiddenFire = hiddenFire;
    }

    internal void ShowWind(FireSimWind wind) => _wind.Present(BurnWind.InView(wind), _loc);

    internal void ShowReading(FieldColumns.Reading? reading)
    {
        _detail.style.display = reading.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        if (reading is not { } r) return;
        _detail.text = Layer switch
        {
            FieldLayer.Heat => _loc.T("Wildfire.HeatView.Here", r.Value, r.Z),
            FieldLayer.Fire => _loc.T("Wildfire.HeatView.FireHere", r.Value, r.Z),
            _ => _loc.T("Wildfire.HeatView.AirHere", r.Smoke, r.Contamination, r.Z)
        };
    }
}
