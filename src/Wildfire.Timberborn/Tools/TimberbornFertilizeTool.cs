using Timberborn.AreaSelectionSystem;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.InputSystem;
using Timberborn.Growing;
using Timberborn.Localization;
using Timberborn.Planting;
using Timberborn.QuickNotificationSystem;
using Timberborn.SingletonSystem;
using Timberborn.ToolSystem;
using Timberborn.ToolSystemUI;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tools;

public sealed class TimberbornFertilizeTool : ITool, IToolDescriptor, IInputProcessor, ILoadableSingleton
{
    private const string CursorKey = "DemolishResourcesCursor";

    private readonly TimberbornFireRuntime _fireRuntime;
    private readonly TimberbornFertilizeDesignationService _designationService;
    private readonly InputService _inputService;
    private readonly ILoc _loc;
    private readonly CursorService _cursorService;
    private readonly AreaBlockObjectPickerFactory _areaBlockObjectPickerFactory;
    private readonly BlockObjectSelectionDrawerFactory _blockObjectSelectionDrawerFactory;
    private readonly QuickNotificationService _quickNotificationService;
    private AreaBlockObjectPicker? _areaBlockObjectPicker;
    private BlockObjectSelectionDrawer? _blockObjectSelectionDrawer;

    public TimberbornFertilizeTool(
        TimberbornFireRuntime fireRuntime,
        TimberbornFertilizeDesignationService designationService,
        InputService inputService,
        ILoc loc,
        CursorService cursorService,
        AreaBlockObjectPickerFactory areaBlockObjectPickerFactory,
        BlockObjectSelectionDrawerFactory blockObjectSelectionDrawerFactory,
        QuickNotificationService quickNotificationService)
    {
        _fireRuntime = fireRuntime ?? throw new ArgumentNullException(nameof(fireRuntime));
        _designationService = designationService ?? throw new ArgumentNullException(nameof(designationService));
        _loc = loc;
        _inputService = inputService ?? throw new ArgumentNullException(nameof(inputService));
        _cursorService = cursorService ?? throw new ArgumentNullException(nameof(cursorService));
        _areaBlockObjectPickerFactory = areaBlockObjectPickerFactory ??
            throw new ArgumentNullException(nameof(areaBlockObjectPickerFactory));
        _blockObjectSelectionDrawerFactory = blockObjectSelectionDrawerFactory ??
            throw new ArgumentNullException(nameof(blockObjectSelectionDrawerFactory));
        _quickNotificationService = quickNotificationService ??
            throw new ArgumentNullException(nameof(quickNotificationService));
    }

    public void Load()
    {
        _areaBlockObjectPicker = _areaBlockObjectPickerFactory.CreatePickingUpwards();
        _blockObjectSelectionDrawer = _blockObjectSelectionDrawerFactory.Create(
            new Color(0.34f, 0.64f, 0.22f, 0.85f),
            new Color(0.24f, 0.52f, 0.16f, 0.28f),
            new Color(0.24f, 0.52f, 0.16f, 0.55f));
    }

    public void Enter()
    {
        _inputService.AddInputProcessor(this);
        _cursorService.SetCursor(CursorKey);
    }

    public void Exit()
    {
        _blockObjectSelectionDrawer?.StopDrawing();
        _areaBlockObjectPicker?.Reset();
        _inputService.RemoveInputProcessor(this);
        _cursorService.ResetCursor();
    }

    public bool ProcessInput()
    {
        return GetAreaBlockObjectPicker().PickBlockObjects<BlockObject>(
            PreviewCallback,
            ActionCallback,
            ShowNoneCallback,
            static _ => true);
    }

    internal string Title => _loc.T("Wildfire.Fertilizer.Tool");

    public ToolDescription DescribeTool() => new ToolDescription.Builder(Title)
        .AddSection(_loc.T("Wildfire.Fertilizer.Description"))
        .Build();

    private void PreviewCallback(
        IEnumerable<BlockObject> blockObjects,
        Vector3Int start,
        Vector3Int end,
        bool selectionStarted,
        bool selectingArea)
    {
        if (!_fireRuntime.IsWildfireEnabled() || _fireRuntime.InitializedGrid is not { } grid)
        {
            ShowNoneCallback();
            return;
        }
        var plants = EligiblePlants(grid, blockObjects, _inputService.IsKeyHeld("AlternateClickableAction"));
        GetBlockObjectSelectionDrawer().Draw(plants.Select(item => item.Plant), start, end, selectingArea);
    }

    private void ActionCallback(
        IEnumerable<BlockObject> blockObjects,
        Vector3Int start,
        Vector3Int end,
        bool selectionStarted,
        bool selectingArea)
    {
        _blockObjectSelectionDrawer?.StopDrawing();
        try
        {
            FireGrid grid = GetFireGrid();
            bool remove = _inputService.IsKeyHeld("AlternateClickableAction");
            int count = ApplyDesignations(grid, blockObjects, remove);

            if (count == 0)
            {
                _quickNotificationService.SendNotification(
                    _loc.T(remove ? "Wildfire.Fertilizer.NoneToCancel" : "Wildfire.Fertilizer.NoneToMark"));
                return;
            }
            _quickNotificationService.SendNotification(
                _loc.T(remove ? "Wildfire.Fertilizer.Cancelled" : "Wildfire.Fertilizer.Marked", count));
            Debug.Log(
                "wildfire_fertilize_tool_applied " +
                $"cell_count={count} " +
                $"remove={remove.ToString().ToLowerInvariant()} " +
                $"total_fertilize_designations={_designationService.FertilizeDesignationCount}");
        }
        catch (InvalidOperationException exception)
        {
            _quickNotificationService.SendWarningNotification($"Wildfire: {exception.Message}");
            Debug.LogWarning(
                "wildfire_fertilize_tool_failed " +
                $"reason={TimberbornQaCommandBridge.FormatToken(exception.Message)}");
        }
    }

    private void ShowNoneCallback()
    {
        GetBlockObjectSelectionDrawer().StopDrawing();
    }

    // Recheck at release because a plant can ripen or a farmer can
    // finish a delivery during a drag. Cancellation must still work on ripe plants.
    private IEnumerable<(BlockObject Plant, int Cell)> EligiblePlants(
        FireGrid grid, IEnumerable<BlockObject> blocks, bool remove)
    {
        foreach (var block in blocks)
        {
            if (!block || !block.Positioned || block.IsPreview || block.GetComponent<Plantable>() is null) continue;
            var p = block.CoordinatesAtBaseZ;
            if ((uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth) continue;
            int cell = grid.ToIndex(p.x, p.y, p.z);
            bool pending = _designationService.HasFertilizeDesignation(cell);
            if (remove)
            {
                if (pending) yield return (block, cell);
                continue;
            }
            if (!pending && block.GetComponent<Growable>()?.GrowthInProgress == true &&
                _fireRuntime.CanAcceptFertileAsh(cell)) yield return (block, cell);
        }
    }

    private int ApplyDesignations(FireGrid grid, IEnumerable<BlockObject> blocks, bool remove)
    {
        var cells = EligiblePlants(grid, blocks, remove).Select(item => item.Cell).Distinct().ToArray();
        foreach (int cell in cells)
            if (remove) _designationService.RemoveFertilizeDesignation(cell);
            else _designationService.AddFertilizeDesignation(cell);
        return cells.Length;
    }

    private FireGrid GetFireGrid()
    {
        if (!_fireRuntime.IsWildfireEnabled()) throw new InvalidOperationException("Wildfire is disabled.");
        return _fireRuntime.InitializedGrid ?? throw new InvalidOperationException("Wildfire is still loading.");
    }

    private AreaBlockObjectPicker GetAreaBlockObjectPicker()
    {
        return _areaBlockObjectPicker ??
            throw new InvalidOperationException("Wildfire fertilize tool picker is not initialized.");
    }

    private BlockObjectSelectionDrawer GetBlockObjectSelectionDrawer()
    {
        return _blockObjectSelectionDrawer ??
            throw new InvalidOperationException("Wildfire fertilize tool selection drawer is not initialized.");
    }
}
