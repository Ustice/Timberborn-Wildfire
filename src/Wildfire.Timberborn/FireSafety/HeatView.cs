using Timberborn.AssetSystem;
using Timberborn.CoreUI;
using Timberborn.LevelVisibilitySystem;
using Timberborn.InputSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.TooltipSystem;
using Timberborn.TerrainSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

public sealed class HeatView : ILoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
{
    private readonly UILayout _layout;
    private readonly VisualElementLoader _views;
    private readonly ITooltipRegistrar _tips;
    private readonly IAssetLoader _assets;
    private readonly ILoc _loc;
    private readonly TimberbornPlayerFireAlertCameraFocus _camera;
    private Button _findPeak = null!;
    private readonly ILevelVisibilityService _levels;
    private readonly ITerrainService _terrain;
    private readonly InputService _input;
    private HeatColumns.Reading? _hover;
    private Label _detail = null!;
    private readonly EventBus _events;
    private readonly TimberbornFireRuntime _runtime;
    private VisualElement _root = null!, _legend = null!;
    private Toggle _toggle = null!;
    private HeatTiles _tiles = null!;
    private Label _label = null!;
    private long _revision = -1;
    private int _top;
    private float _next;
    private bool _shown;

    public HeatView(UILayout layout, VisualElementLoader views, ITooltipRegistrar tips, IAssetLoader assets,
        ILoc loc, ILevelVisibilityService levels, EventBus events, TimberbornFireRuntime runtime, ITerrainService terrain,
        InputService input, TimberbornPlayerFireAlertCameraFocus camera)
    {
        _layout = layout;
        _views = views;
        _tips = tips;
        _assets = assets;
        _loc = loc;
        _levels = levels;
        _events = events;
        _terrain = terrain;
        _input = input;
        _camera = camera;
        _runtime = runtime;
    }

    public void Load()
    {
        _root = _views.LoadVisualElement("Common/SquareToggle");
        // SquareToggle can be the toggle itself. Keep its native name for USS.
        _toggle = _root as Toggle ?? _root.Q<Toggle>("Toggle");
        if (_toggle is null)
        {
            Debug.LogWarning("Wildfire heat view unavailable. Missing native square toggle.");
            return;
        }
        _root.AddToClassList("wildfire-heat-view");
        var icon = new Image { sprite = _assets.Load<Sprite>("Sprites/FireResponse/HeatSensor"),
            pickingMode = PickingMode.Ignore };
        icon.style.position = Position.Absolute;
        icon.style.left = icon.style.top = icon.style.right = icon.style.bottom = 3;
        _toggle.Add(icon);
        _tips.Register(_root, () => _loc.T("Wildfire.HeatView.Toggle"));
        _tiles = new HeatTiles(_terrain);
        _legend = FirePanel.Section("WildfireHeatLegend");
        _legend.style.position = Position.Absolute;
        _legend.style.top = 32;
        _legend.style.left = Length.Percent(50);
        _legend.style.translate = new Translate(Length.Percent(-50), 0, 0);
        _legend.style.minWidth = 184;
        _legend.pickingMode = PickingMode.Ignore;
        _label = FirePanel.Text();
        _label.pickingMode = PickingMode.Ignore;
        _legend.Add(_label);
        _findPeak = FirePanel.ActionButton(string.Empty, FindPeak);
        _findPeak.style.marginTop = _findPeak.style.marginBottom = 0;
        _findPeak.style.height = 24;
        _findPeak.style.display = DisplayStyle.None;
        _legend.Add(_findPeak);
        var scale = new VisualElement { pickingMode = PickingMode.Ignore };
        scale.style.flexDirection = FlexDirection.Row;
        scale.style.marginTop = 4;
        for (int value = 1; value <= LocalReadings.MaximumHeat; value++)
        {
            var step = new VisualElement { pickingMode = PickingMode.Ignore };
            step.style.flexGrow = 1;
            step.style.height = 6;
            step.style.backgroundColor = HeatTiles.ColorFor(value);
            scale.Add(step);
        }
        _legend.Add(scale);
        _detail = FirePanel.Text();
        _detail.style.marginTop = 4;
        _detail.style.color = (Color)new Color32(249, 201, 123, 255);
        _detail.pickingMode = PickingMode.Ignore;
        _detail.style.display = DisplayStyle.None;
        _legend.Add(_detail);
        _toggle.SetValueWithoutNotify(false);
        _toggle.RegisterValueChangedCallback(e => Show(e.newValue));
        Show(false);
        _events.Register(this);
    }

    [OnEvent]
    public void OnShowPrimaryUI(ShowPrimaryUIEvent _)
    {
        _layout.AddTopRightButton(_root, 5);
        _layout.AddAbsoluteItem(_legend);
        // Absolute-items sits in front of the toolbar and entity panels.
        // Put the map beneath the other children of the same game UI.
        _legend.parent.parent.Insert(0, _tiles);
        _shown = true;
    }

    private void Show(bool enabled)
    {
        _legend.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
        _tiles.style.display = DisplayStyle.None;
        _findPeak.style.display = DisplayStyle.None;
        _revision = -1;
        _next = 0;
    }

    private void FindPeak()
    {
        // A click can arrive during the 200 ms between samples. Refresh once
        // on demand if either the field or the cutaway has changed.
        if (!_shown || !_toggle.value || !_runtime.IsWildfireEnabled()) return;
        Refresh(_levels.MaxVisibleLevel);
        if (_revision >= 0 && _tiles.PeakCellIndex is { } cell) _camera.FocusCell(cell);
    }

    private void ReadPointer(Vector2 position)
    {
        var reading = _tiles.Pick(position);
        if (_hover == reading) return;
        _hover = reading;
        _detail.text = reading is { } r ? _loc.T("Wildfire.HeatView.Here", r.Heat, r.Z) : string.Empty;
        _detail.style.display = reading.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
    }

    public void UpdateSingleton()
    {
        if (!_shown) return;
        if (_toggle.value)
        {
            _tiles.TrackCamera();
            ReadPointer(_input.MouseOverUI ? new Vector2(-1, -1) : _input.MousePositionNdc);
        }
        int top = _levels.MaxVisibleLevel;
        if (Time.unscaledTime < _next && (!_toggle.value || _top == top)) return;
        _next = Time.unscaledTime + (_toggle.value ? .2f : .5f);
        bool enabled = _runtime.IsWildfireEnabled();
        _root.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
        if (!enabled) _toggle.value = false;
        if (_toggle.value) Refresh(top);
    }

    private void Refresh(int top)
    {
        if (!_runtime.TryObserveFireField(out var field))
        {
            _tiles.style.display = DisplayStyle.None;
            ReadPointer(new Vector2(-1, -1));
            _findPeak.style.display = DisplayStyle.None;
            _label.style.display = DisplayStyle.Flex;
            _label.text = _loc.T("Wildfire.HeatView.Wait");
            _revision = -1;
            return;
        }
        if (_revision == _runtime.FireObservationRevision && top == _top) return;
        _revision = _runtime.FireObservationRevision;
        _top = top;
        int peak = _tiles.Sample(field, top);
        _label.style.display = peak > 0 ? DisplayStyle.None : DisplayStyle.Flex;
        _findPeak.style.display = peak > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        if (peak > 0) _findPeak.text = _loc.T("Wildfire.HeatView.Peak", peak);
        else _label.text = _loc.T("Wildfire.HeatView.Empty");
        _tiles.style.display = peak > 0 ? DisplayStyle.Flex : DisplayStyle.None;
    }

    public void Unload()
    {
        _shown = false;
        _root?.RemoveFromHierarchy();
        _legend?.RemoveFromHierarchy();
        _tiles?.RemoveFromHierarchy();
    }
}
