using Timberborn.AssetSystem;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.CoreUI;
using Timberborn.InputSystem;
using Timberborn.InputSystemUI;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.TerrainSystem;
using Timberborn.TooltipSystem;
using Timberborn.UILayoutSystem;
using UnityEngine.UIElements;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ignition;

namespace Wildfire.Timberborn.FireSafety;

public sealed class HeatView : ILoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
{
    private readonly UILayout _layout;
    private readonly VisualElementLoader _views;
    private readonly ITooltipRegistrar _tips;
    private readonly IAssetLoader _assets;
    private readonly ILoc _loc;
    private readonly ITimberbornWindProvider _wind;
    private readonly CameraService _camera;
    private readonly SparkFinder _sparks;
    private readonly FireRiskView _risk;
    private readonly EntitySelectionService _selection;
    private readonly WindStreaks _streaks = new();
    private FieldLegend _controls = null!;
    private readonly ILevelVisibilityService _levels;
    private readonly ITerrainService _terrain;
    private readonly InputService _input;
    private readonly HeatViewShortcut _shortcut;
    private BindableToggle? _binding;
    private BindableToggle? _fadeBinding;
    private VisualElement _fadeRoot = null!;
    private Toggle _fadeToggle = null!;
    private FieldPoint? _hover;
    private IReadOnlyCollection<Vector3Int>? _pickups;
    private readonly EventBus _events;
    private readonly TimberbornFireRuntime _runtime;
    private VisualElement _root = null!, _legend = null!;
    private Toggle _toggle = null!;
    private FieldTiles _tiles = null!;
    private long _revision = -1;
    private int _top;
    private float _next;
    private bool _shown;

    public HeatView(UILayout layout, VisualElementLoader views, ITooltipRegistrar tips, IAssetLoader assets,
        ILoc loc, ILevelVisibilityService levels, EventBus events, TimberbornFireRuntime runtime, ITerrainService terrain,
        InputService input, CameraService camera, TimberbornNaturalIgnition ignition, EntitySelectionService selection,
        ITimberbornWindProvider wind, HeatViewShortcut shortcut, FireRiskView risk)
    {
        _risk = risk;
        _selection = selection;
        _shortcut = shortcut;
        _wind = wind;
        _sparks = new SparkFinder(ignition, selection, camera, loc);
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
        (_root, _toggle) = CreateToggle("wildfire-heat-view", "HeatSensor");
        (_fadeRoot, _fadeToggle) = CreateToggle("wildfire-effects-fade", "AirQualitySensor");
        if (_toggle == null || _fadeToggle == null)
        {
            Debug.LogWarning("Wildfire view unavailable. Missing native square toggle.");
            return;
        }
        _fadeToggle.SetValueWithoutNotify(false);
        _tiles = new FieldTiles(_terrain);
        _controls = new FieldLegend(_loc, FindPeak, FindPost, ChangeLayer, _sparks.CreateRow(_tips));
        _controls.RegisterTips(_tips);
        _legend = _controls.Root;
        _toggle.SetValueWithoutNotify(false);
        Show(false);
        _events.Register(this);
    }

    private (VisualElement, Toggle) CreateToggle(string style, string iconName)
    {
        var root = _views.LoadVisualElement("Common/SquareToggle");
        var toggle = root as Toggle ?? root.Q<Toggle>("Toggle");
        root.AddToClassList(style);
        var icon = new Image { sprite = _assets.Load<Sprite>("Sprites/FireResponse/" + iconName),
            pickingMode = PickingMode.Ignore };
        icon.style.position = Position.Absolute;
        icon.style.left = icon.style.top = icon.style.right = icon.style.bottom = 3;
        toggle?.Add(icon);
        return (root, toggle!);
    }

    [OnEvent]
    public void OnShowPrimaryUI(ShowPrimaryUIEvent _)
    {
        if (_shown) return;
        _binding = _shortcut.Connect(_root, _toggle, Show);
        _fadeBinding = _shortcut.ConnectFade(_fadeRoot, _fadeToggle, fade => _runtime.FadeFireEffects = fade);
        SetAvailable(_runtime.IsWildfireEnabled());
        _layout.AddTopRightButton(_root, 5);
        _layout.AddTopRightButton(_fadeRoot, 6);
        _layout.AddAbsoluteItem(_legend);
        // Absolute-items sits in front of the toolbar and entity panels.
        // Put the map beneath the other children of the same game UI.
        _legend.parent.parent.Insert(0, _tiles);
        _legend.parent.parent.Insert(1, _streaks);
        _shown = true;
    }

    private void SetAvailable(bool enabled)
    {
        // Hiding the root alone leaves native keyboard input active.
        _root.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
        _toggle.SetEnabled(enabled);
        _fadeRoot.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
        _fadeToggle.SetEnabled(enabled);
        if (enabled) return;
        _toggle.value = false;
        _fadeToggle.value = false;
    }

    private void Show(bool enabled)
    {
        _legend.style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
        _tiles.style.display = DisplayStyle.None;
        _risk.Hide();
        _streaks.Hide();
        _pickups = null;
        _controls.Present(null);
        _sparks.Reset(false, _levels.MaxVisibleLevel);
        ReadPointer(new Vector2(-1, -1));
        _revision = -1;
        _next = 0;
    }

    private void ChangeLayer()
    {
        Show(_toggle.value);
        if (_shown && _toggle.value && _runtime.IsWildfireEnabled()) Refresh(_levels.MaxVisibleLevel);
    }

    private void FindPost(bool ready)
    {
        _sparks.Cancel();
        if (_risk.NextPost(ready, _selection.SelectedObject) is not { } post) return;
        if (_levels.MaxVisibleLevel < post.Coordinates.z) _levels.SetMaxVisibleLevel(post.Coordinates.z);
        _selection.Select(post);
        // Native focus projects onto level zero. At close zoom on high
        // terrain that can leave the selected station behind the camera.
        var selected = _selection.SelectedObject;
        if (selected && selected.GetComponent<BlockObject>() == post)
            _camera.MoveTargetTo(selected.CameraTargetPosition);
    }

    private void FindPeak(bool marker)
    {
        // A click can arrive during the 200 ms between samples. Refresh once
        // on demand if either the field or the cutaway has changed.
        if (!_shown || !_toggle.value || !_runtime.IsWildfireEnabled()) return;
        Refresh(_levels.MaxVisibleLevel);
        if (_revision >= 0 && (marker ? _tiles.MarkerCenter : _tiles.PeakCenter) is { } center) _camera.MoveTargetTo(center);
    }

    private void ReadPointer(Vector2 position)
    {
        var reading = _tiles.Pick(position);
        if (_hover == reading) return;
        _hover = reading;
        _controls.ShowReading(reading);
    }

    public void UpdateSingleton()
    {
        if (!_shown) return;
        if (_toggle.value) _tiles.TrackCamera();
        if (_toggle.value && _controls.Layer != FieldMap.Risk)
        {
            ReadPointer(_input.MouseOverUI ? new Vector2(-1, -1) : _input.MousePositionNdc);
        }
        int top = _levels.MaxVisibleLevel;
        if (_toggle.value && _revision >= 0 && _controls.Layer == FieldMap.Risk)
        {
            _sparks.Advance(top);
            _risk.Advance(top);
            _streaks.Advance(_wind.CurrentWind);
            _controls.ShowCoverage(_risk.ReadyPosts, _risk.CheckPosts);
            if (_top != top || !ReferenceEquals(_pickups, _risk.Pickups))
            {
                _pickups = _risk.Pickups;
                _tiles.ShowWater(_pickups);
            }
        }
        if (Time.unscaledTime < _next && (!_toggle.value || _top == top)) return;
        _next = Time.unscaledTime + (_toggle.value ? .2f : .5f);
        bool enabled = _runtime.IsWildfireEnabled();
        if (_toggle.enabledSelf != enabled) SetAvailable(enabled);
        if (_toggle.value) Refresh(top);
    }

    private void Refresh(int top)
    {
        // The player can rotate the camera with the simulation paused.
        _controls.ShowWind(_wind.CurrentWind);
        if (!_runtime.TryObserveFireField(out var field))
        {
            _tiles.style.display = DisplayStyle.None;
            ReadPointer(new Vector2(-1, -1));
            _controls.Present(null, unavailable: _runtime.MissingComputeBundle ? "Wildfire.HeatView.MissingBundle" :
                _runtime.InitializationFailure != null ? "Wildfire.HeatView.Failed" : null);
            _risk.Hide();
            _streaks.Hide();
            _pickups = null;
            if (_revision >= 0) _sparks.Reset(false, top);
            _revision = -1;
            return;
        }
        if (_revision == _runtime.FireObservationRevision && top == _top) return;
        if (_revision < 0) _sparks.Reset(_controls.Layer == FieldMap.Risk, top);
        _revision = _runtime.FireObservationRevision;
        int previousTop = _top;
        _top = top;
        if (_controls.Layer == FieldMap.Risk)
        {
            _controls.ShowRisk(_risk.HasBells);
            return;
        }
        var peaks = _tiles.Sample(field, top, _controls.Layer);
        _controls.Present(peaks);
        // The next repaint builds new hit targets. Do not show a reading
        // from the previous cutaway while those targets are unavailable.
        if (_top != previousTop || !peaks.Any) ReadPointer(new Vector2(-1, -1));
        _tiles.style.display = peaks.Any ? DisplayStyle.Flex : DisplayStyle.None;
    }

    public void Unload()
    {
        _shown = false;
        _binding?.Unbind();
        _binding = null;
        _fadeBinding?.Unbind();
        _fadeBinding = null;
        _runtime.FadeFireEffects = false;
        _fadeRoot?.RemoveFromHierarchy();
        _risk.Hide();
        _streaks.Hide();
        _sparks.Cancel();
        _root?.RemoveFromHierarchy();
        _legend?.RemoveFromHierarchy();
        _tiles?.RemoveFromHierarchy();
        _streaks.RemoveFromHierarchy();
    }
}
