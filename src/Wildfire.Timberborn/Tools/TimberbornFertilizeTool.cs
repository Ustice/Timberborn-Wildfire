using Timberborn.AreaSelectionSystem;
using Timberborn.AreaSelectionSystemUI;
using Timberborn.BlockSystem;
using Timberborn.InputSystem;
using Timberborn.Localization;
using Timberborn.Planting;
using Timberborn.QuickNotificationSystem;
using Timberborn.SelectionSystem;
using Timberborn.TerrainQueryingSystem;
using Timberborn.ToolSystem;
using Timberborn.ToolSystemUI;
using UnityEngine;

namespace Wildfire.Timberborn.Tools;

// Select the same soil layer as Timberborn's planting tool, including unplanted
// and harvested plots. The mark belongs to that exact layer in a stacked farm.
public sealed class TimberbornFertilizeTool : ITool, IToolDescriptor, IInputProcessor
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly TimberbornFertilizeDesignationService _designations;
    private readonly FertilizerArea _area;
    private readonly InputService _input;
    private readonly ILoc _loc;
    private readonly CursorService _cursor;
    private readonly AreaPicker _picker;
    private readonly TerrainAreaService _terrain;
    private readonly PlantingService _planting;
    private readonly IBlockService _blocks;
    private readonly AreaHighlightingService _highlights;
    private readonly RollingHighlighter _preview = new(new Highlighter());
    private readonly List<Plantable> _selection = new();
    private readonly MeasurableAreaDrawer _measurements;
    private readonly QuickNotificationService _notifications;

    public TimberbornFertilizeTool(
        TimberbornFireRuntime runtime, TimberbornFertilizeDesignationService designations,
        InputService input, ILoc loc, CursorService cursor, AreaPicker picker,
        TerrainAreaService terrain, PlantingService planting, IBlockService blocks,
        AreaHighlightingService highlights, MeasurableAreaDrawer measurements,
        QuickNotificationService notifications, FertilizerArea area)
    {
        _runtime = runtime;
        _designations = designations;
        _input = input;
        _loc = loc;
        _cursor = cursor;
        _picker = picker;
        _terrain = terrain;
        _planting = planting;
        _blocks = blocks;
        _highlights = highlights;
        _measurements = measurements;
        _notifications = notifications;
        _area = area;
    }

    internal string Title => _loc.T("Wildfire.Fertilizer.Tool");
    private bool Removing => _input.IsKeyHeld("AlternateClickableAction");

    public ToolDescription DescribeTool() => new ToolDescription.Builder(Title)
        .AddSection(_loc.T("Wildfire.Fertilizer.Description")).Build();

    public void Enter()
    {
        _input.AddInputProcessor(this);
        ShowArea();
        _cursor.SetCursor("DemolishResourcesCursor");
    }

    public void Exit()
    {
        _preview.UnhighlightAllPrimary();
        _area.Hide();
        _picker.Reset();
        _input.RemoveInputProcessor(this);
        _cursor.ResetCursor();
    }

    private void ShowArea() =>
        _area.Show(_runtime.IsWildfireEnabled() ? _runtime.InitializedGrid : null, _designations.Orders);

    public bool ProcessInput()
    {
        ShowArea();
        return _picker.PickTerrainIntArea(
            (area, ray) => Preview(_terrain.InMapLeveledCoordinates(area, ray), Removing),
            (area, ray) => ApplyDesignations(_terrain.InMapLeveledCoordinates(area, ray), Removing),
            _preview.UnhighlightAllPrimary);
    }

    internal IEnumerable<(Vector3Int Soil, int Cell, Plantable? Plant)> Selection(IEnumerable<Vector3Int> area, bool remove)
    {
        if (!_runtime.IsWildfireEnabled() || _runtime.InitializedGrid is not { } grid) yield break;
        foreach (var p in area)
        {
            if ((uint)p.x >= grid.Width || (uint)p.y >= grid.Height || (uint)p.z >= grid.Depth) continue;
            int cell = grid.ToIndex(p.x, p.y, p.z);
            if (remove ? !_designations.HasFertilizeDesignation(cell) : _designations.Orders.Maintained(cell)) continue;
            var plant = _blocks.GetBottomObjectComponentAt<Plantable>(p);
            if (remove || plant || _planting.IsResourceAt(p)) yield return (p, cell, plant);
        }
    }

    private void Preview(IEnumerable<Vector3Int> area, bool remove)
    {
        // The native area highlighter always uses the same orange on foliage.
        // Give each operation a distinct primary color above the gold area.
        var color = remove ? new Color(1f, .18f, .08f, .85f) : new Color(.2f, 1f, .48f, .85f);
        _selection.Clear();
        foreach (var (soil, _, plant) in Selection(area, remove))
        {
            _measurements.AddMeasurableCoordinates(soil);
            _highlights.DrawTile(soil, color);
            if (plant is not null && plant && plant.GetComponent<HighlightableObject>()) _selection.Add(plant);
        }
        _preview.HighlightPrimary(_selection, color);
        _selection.Clear();
    }

    private int ApplyDesignations(IEnumerable<Vector3Int> area, bool remove)
    {
        _preview.UnhighlightAllPrimary();
        int count = 0;
        foreach (var (_, cell, _) in Selection(area, remove))
        {
            if (remove) _designations.RemoveFertilizeDesignation(cell);
            else _designations.AddFertilizeDesignation(cell);
            count++;
        }
        if (count == 0)
            _notifications.SendNotification(_loc.T(remove ? "Wildfire.Fertilizer.NoneToCancel" : "Wildfire.Fertilizer.NoneToMark"));
        else
        {
            _notifications.SendNotification(_loc.T(remove ? "Wildfire.Fertilizer.Cancelled" : "Wildfire.Fertilizer.Marked", count));
            Debug.Log($"wildfire_fertilize_tool_applied cell_count={count} remove={remove.ToString().ToLowerInvariant()} " +
                $"total_fertilize_designations={_designations.FertilizeDesignationCount}");
        }
        return count;
    }
}
