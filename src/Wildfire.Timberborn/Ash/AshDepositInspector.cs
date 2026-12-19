using Timberborn.AssetSystem;
using Timberborn.CursorToolSystem;
using Timberborn.InputSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Ash;

// Ash belongs to the field. Selecting it must not create a second, haulable inventory.
// Observe clicks before CursorTool consumes them and leave selection of real objects to it.
public sealed class AshDepositInspector
    : ILoadableSingleton, IPriorityInputProcessor, IInputProcessor, ILateUpdatableSingleton
{
    private readonly InputService _input;
    private readonly ToolService _tools;
    private readonly CursorCoordinatesPicker _picker;
    private readonly SelectableObjectRaycaster _raycaster;
    private readonly EntitySelectionService _selection;
    private readonly TimberbornFireRuntime _runtime;
    private readonly UILayout _layout;
    private readonly ILevelVisibilityService _levels;
    private readonly ILoc _loc;
    private readonly IAssetLoader _assets;
    private readonly VisualElement _card = FirePanel.Section("WildfireAshDeposit");
    private readonly Image _icon = new();
    private readonly Label _name = FirePanel.Text();
    private readonly Label _count = FirePanel.Text();
    private Vector3Int? _tile;
    private NearbyAsh? _shown;
    private long _revision;

    public AshDepositInspector(InputService input, ToolService tools, CursorCoordinatesPicker picker,
    SelectableObjectRaycaster raycaster, EntitySelectionService selection, TimberbornFireRuntime runtime,
    UILayout layout, ILevelVisibilityService levels, ILoc loc, IAssetLoader assets)
    {
        _input = input;
        _tools = tools;
        _picker = picker;
        _raycaster = raycaster;
        _selection = selection;
        _runtime = runtime;
        _layout = layout;
        _levels = levels;
        _loc = loc;
        _assets = assets;
    }

    public void Load()
    {
        var style = _card.style;
        style.position = Position.Absolute;
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        style.left = style.top = 0;
        style.borderBottomWidth = 2;
        style.borderBottomColor = (Color)new Color32(211, 177, 109, 255);
        _icon.style.width = _icon.style.height = 30;
        _icon.style.marginRight = _count.style.marginLeft = 10;
        _count.style.color = (Color)new Color32(255, 214, 129, 255);
        _card.Add(_icon);
        _card.Add(_name);
        _card.Add(_count);
        foreach (var child in _card.Children()) child.pickingMode = PickingMode.Ignore;
        _card.pickingMode = PickingMode.Ignore;
        _input.AddInputProcessor((IPriorityInputProcessor)this);
    }

    void IPriorityInputProcessor.ProcessInput()
    {
        if (!_input.MainMouseButtonDown || _input.MouseOverUI || _tools.ActiveTool is not CursorTool) return;
        Clear();
        if (!_runtime.HasAshDeposits || _raycaster.TryHitSelectableObjectIncludeTerrainStump(out _)) return;
        if (_picker.Pick() is { } hit) Inspect(hit.TileCoordinates);
    }

    bool IInputProcessor.ProcessInput()
    {
        if (_tile == null || !_input.Cancel) return false;
        Clear();
        return true;
    }

    private void Inspect(Vector3Int tile)
    {
        if (_runtime.LooseAshAt(tile) is not { } deposit) return;
        _tile = tile;
        _revision = _runtime.FireObservationRevision;
        Show(deposit);
        _layout.AddAbsoluteItem(_card);
        _input.AddInputProcessor((IInputProcessor)this);
    }

    private void Show(NearbyAsh deposit)
    {
        bool toxic = deposit.Contamination > 0;
        string good = toxic ? "ContaminatedAsh" : "FertileAsh";
        if (_shown?.Contamination != deposit.Contamination)
        {
            _icon.sprite = _assets.Load<Sprite>($"Sprites/Goods/{good}Icon");
            _name.text = _loc.T($"Good.{good}.DisplayName");
        }
        _count.text = deposit.Strength.ToString();
        _shown = deposit;
    }

    public void LateUpdateSingleton()
    {
        if (_tile is not { } tile) return;
        if (_selection.IsAnythingSelected || _tools.ActiveTool is not CursorTool ||
            tile.z > _levels.MaxVisibleLevel || !_runtime.IsWildfireEnabled())
        { Clear(); return; }
        if (_revision != _runtime.FireObservationRevision)
        {
            _revision = _runtime.FireObservationRevision;
            if (_runtime.LooseAshAt(tile) is not { } next) { Clear(); return; }
            if (_shown != next) Show(next);
        }
        var camera = Camera.main;
        var p = camera ? camera.WorldToViewportPoint(new Vector3(tile.x + .5f, tile.z, tile.y + .5f)) : Vector3.zero;
        bool visible = p.z > 0 && p.x is >= 0 and <= 1 && p.y is >= 0 and <= 1;
        _card.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (!visible || float.IsNaN(_card.layout.width)) return;
        var size = _card.parent.contentRect.size;
        float x = Mathf.Clamp(p.x * size.x - _card.layout.width / 2, 0, Mathf.Max(0, size.x - _card.layout.width));
        _card.style.translate = new Translate(x, Mathf.Max(0, (1 - p.y) * size.y - _card.layout.height - 16), 0);
    }

    private void Clear()
    {
        if (_tile == null) return;
        _tile = null;
        _shown = null;
        _input.RemoveInputProcessor(this);
        _card.RemoveFromHierarchy();
    }
}
