using Timberborn.CursorToolSystem;
using Timberborn.InputSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;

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
    private readonly AshDepositPanel _panel;
    private readonly AreaHighlightingService _highlights;
    private static readonly Color Hover = new(.36f, 1f, .94f, .48f);
    private static readonly Color Selected = new(.21f, .94f, 1f, .72f);
    private Vector3Int? _tile;
    private long _revision;

    public AshDepositInspector(InputService input, ToolService tools, CursorCoordinatesPicker picker,
        SelectableObjectRaycaster raycaster, EntitySelectionService selection, TimberbornFireRuntime runtime,
        UILayout layout, ILevelVisibilityService levels, AshDepositPanel panel, AreaHighlightingService highlights)
    {
        _input = input;
        _tools = tools;
        _picker = picker;
        _raycaster = raycaster;
        _selection = selection;
        _runtime = runtime;
        _layout = layout;
        _levels = levels;
        _panel = panel;
        _highlights = highlights;
    }

    public void Load() => _input.AddInputProcessor((IPriorityInputProcessor)this);

    void IPriorityInputProcessor.ProcessInput()
    {
        if (_input.MouseOverUI || _tools.ActiveTool is not CursorTool) return;
        bool click = _input.MainMouseButtonDown;
        if (click) Clear();
        if (!_runtime.HasAshDeposits || !_runtime.IsWildfireEnabled() || _picker.Pick() is not { } hit) return;
        var tile = hit.TileCoordinates;
        if (tile.z > _levels.MaxVisibleLevel || tile == _tile || !_runtime.HasLooseAsh(tile) ||
            _raycaster.TryHitSelectableObjectIncludeTerrainStump(out _)) return;
        if (click) Inspect(tile);
        else _highlights.DrawTile(tile, Hover);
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
        _panel.Show(tile, deposit, Clear);
        _layout.AddAbsoluteItem(_panel.Root);
        _input.AddInputProcessor((IInputProcessor)this);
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
            _panel.Update(next);
        }
        _highlights.DrawTile(tile, Selected);
        _panel.Tick();
    }

    private void Clear()
    {
        if (_tile == null) return;
        _tile = null;
        _input.RemoveInputProcessor(this);
        _panel.Hide();
    }
}
