using Timberborn.AreaSelectionSystem;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.InputSystem;
using Timberborn.Growing;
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
        CursorService cursorService,
        AreaBlockObjectPickerFactory areaBlockObjectPickerFactory,
        BlockObjectSelectionDrawerFactory blockObjectSelectionDrawerFactory,
        QuickNotificationService quickNotificationService)
    {
        _fireRuntime = fireRuntime ?? throw new ArgumentNullException(nameof(fireRuntime));
        _designationService = designationService ?? throw new ArgumentNullException(nameof(designationService));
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

    public ToolDescription DescribeTool()
    {
        return new ToolDescription.Builder("Fertilize with fertile ash")
            .AddSection("Mark growing crops, trees, or bushes for one unit of FertileAsh each. Farmers and foresters fetch ash from district storage and carry it to plants in their working range. Re-mark after completion to add another unit, up to three. Select a marked plant to cancel its pending order.")
            .Build();
    }

    private void PreviewCallback(
        IEnumerable<BlockObject> blockObjects,
        Vector3Int start,
        Vector3Int end,
        bool selectionStarted,
        bool selectingArea)
    {
        GetBlockObjectSelectionDrawer().Draw(blockObjects, start, end, selectingArea);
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

            if (count > 0)
            {
                _quickNotificationService.SendNotification(
                    remove
                        ? $"Wildfire: removed {count} fertile ash designations."
                        : $"Wildfire: designated {count} cells for fertile ash application.");
                Debug.Log(
                    "wildfire_fertilize_tool_applied " +
                    $"cell_count={count} " +
                    $"remove={remove.ToString().ToLowerInvariant()} " +
                    $"total_fertilize_designations={_designationService.FertilizeDesignationCount}");
            }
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

    private int ApplyDesignations(FireGrid grid, IEnumerable<BlockObject> blocks, bool remove)
    {
        var cells = blocks.Where(block => block.GetComponent<Plantable>() is not null &&
                (remove || block.GetComponent<Growable>()?.GrowthInProgress == true))
            .Select(block => block.CoordinatesAtBaseZ)
            .Where(p => (uint)p.x < grid.Width && (uint)p.y < grid.Height && (uint)p.z < grid.Depth)
            .Select(p => grid.ToIndex(p.x, p.y, p.z)).Distinct().ToArray();
        foreach (int cell in cells)
            if (remove) _designationService.RemoveFertilizeDesignation(cell);
            else _designationService.AddFertilizeDesignation(cell);
        return cells.Length;
    }

    private FireGrid GetFireGrid()
    {
        TimberbornQaCommandState state = _fireRuntime.GetState();
        if (!state.WildfireEnabled)
        {
            throw new InvalidOperationException("Wildfire is disabled.");
        }

        if (!state.IsSimulatorIntegrated || state.Width is null || state.Height is null || state.Depth is null)
        {
            throw new InvalidOperationException("Wildfire runtime is not initialized yet.");
        }

        return new FireGrid(state.Width.Value, state.Height.Value, state.Depth.Value);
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
