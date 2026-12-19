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
    private readonly Button _findMarker;
    private readonly Button[] _tabs;
    private readonly Label _label = Text();
    private readonly WindIndicator _wind = new();
    private readonly Label _detail = Text();
    private readonly VisualElement _scale = new() { pickingMode = PickingMode.Ignore };
    private FieldPeaks? _peaks;

    internal VisualElement Root { get; } = FirePanel.Section("WildfireHeatLegend");
    internal FieldMap Layer { get; private set; }

    internal FieldLegend(ILoc loc, Action<bool> findPeak, Action onChanged, VisualElement prevention)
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
        _tabs = new[] { Tab(FieldMap.Heat), Tab(FieldMap.Air) };
        foreach (var tab in _tabs) row.Add(tab);
        row.style.marginBottom = 4;
        Root.Add(row);
        Root.Add(_label);
        var targets = new VisualElement { pickingMode = PickingMode.Ignore };
        targets.style.flexDirection = FlexDirection.Row;
        _findPeak = Target(() => findPeak(false));
        _findMarker = Target(() => findPeak(true));
        targets.Add(_findPeak);
        targets.Add(_findMarker);
        Root.Add(targets);
        _scale.style.flexDirection = FlexDirection.Row;
        _scale.style.marginTop = 4;
        Root.Add(_scale);
        Root.Add(_wind);
        Root.Add(prevention);
        _detail.style.marginTop = 4;
        Root.Add(_detail);
        SetLayer(FieldMap.Heat);
    }

    private static Label Text()
    {
        var label = FirePanel.Text();
        label.pickingMode = PickingMode.Ignore;
        label.style.alignSelf = Align.Center;
        return label;
    }

    private static Button Target(Action onClick)
    {
        var button = FirePanel.ActionButton(string.Empty, onClick);
        button.style.marginTop = button.style.marginBottom = 0;
        button.style.flexGrow = 1;
        button.style.height = 24;
        return button;
    }

    private Button Tab(FieldMap layer)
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
        tips.Register(_tabs[(int)FieldMap.Heat], () => _loc.T("Wildfire.HeatView.HeatHelp"));
        tips.Register(_tabs[(int)FieldMap.Air], () => _loc.T("Wildfire.HeatView.AirHelp"));
    }

    private void Select(FieldMap layer)
    {
        if (layer == Layer) return;
        SetLayer(layer);
        _onChanged();
    }

    private void SetLayer(FieldMap layer)
    {
        Layer = layer;
        int levels = layer == FieldMap.Heat ? LocalReadings.MaximumHeat : LocalReadings.MaximumSmoke;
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

    internal void Present(FieldPeaks? peaks, string? unavailable = null)
    {
        if (peaks.HasValue && peaks == _peaks) return;
        _peaks = peaks;
        var p = peaks.GetValueOrDefault();
        bool heat = Layer == FieldMap.Heat;
        _label.style.display = !p.Any || p.HiddenFire.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        _findPeak.style.display = p.Background > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        _findMarker.style.display = p.Marker > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (!peaks.HasValue)
            _label.text = _loc.T(unavailable ?? "Wildfire.HeatView.Wait");
        else if (p.HiddenFire is int level)
            _label.text = _loc.T("Wildfire.HeatView.FireAbove", level);
        else if (!p.Any)
            _label.text = _loc.T(heat ? "Wildfire.HeatView.Empty" : "Wildfire.HeatView.SmokeEmpty");
        if (p.Background > 0)
            _findPeak.text = _loc.T(heat ? "Wildfire.HeatView.Peak" : "Wildfire.HeatView.SmokePeak", p.Background);
        if (p.Marker > 0)
            _findMarker.text = _loc.T(heat ? "Wildfire.HeatView.FirePeak" : "Wildfire.HeatView.ContaminationPeak", p.Marker);
    }

    internal void ShowWind(FireSimWind wind) => _wind.Present(BurnWind.InView(wind), _loc);

    internal void ShowReading(FieldPoint? point)
    {
        _detail.style.display = point.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
        if (point is not { } p) return;
        if (Layer == FieldMap.Heat)
        {
            var heat = p.Background is { } t ? _loc.T("Wildfire.HeatView.Here", t.Value, t.Z) : "";
            var fire = p.Marker is { } f ? _loc.T("Wildfire.HeatView.FireHere", f.Value, f.Z) : "";
            _detail.text = heat.Length > 0 && fire.Length > 0 ? heat + "\n" + fire : heat + fire;
        }
        else if (p.Background is { } smoke)
        {
            _detail.text = Air(smoke);
            if (p.Marker is { } toxic && smoke.Z != toxic.Z)
                _detail.text += "\n" + Air(toxic);
        }

        string Air(FieldColumns.Reading r) => _loc.T("Wildfire.HeatView.AirHere", r.Smoke, r.Contamination, r.Z);
    }
}
