using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

public sealed record TimberbornQaSelectedCropTarget(
    int CellIndex,
    int X,
    int Y,
    int Z,
    string TargetSource);

public sealed class TimberbornSelectedCropTargetProvider : IQaCropSelection
{
    private readonly EntitySelectionService _selectionService;

    public TimberbornSelectedCropTargetProvider(EntitySelectionService selectionService)
    {
        _selectionService = selectionService ?? throw new ArgumentNullException(nameof(selectionService));
    }

    public TimberbornSelectedCropTargetDiagnostics LastDiagnostics { get; private set; } =
        TimberbornSelectedCropTargetDiagnostics.Empty;

    public TimberbornLiveCropBurnDamageTargets CollectSelectedTargets(FireGrid grid)
    {
        if (!_selectionService.IsAnythingSelected ||
            _selectionService.SelectedObject is not { } selectedObject ||
            !selectedObject.TryGetComponent(out BlockObject blockObject))
        {
            return TimberbornLiveCropBurnDamageTargetCollector.CollectCandidates(
                grid, Array.Empty<TimberbornLiveCropBurnDamageCandidate>());
        }

        return SelectedCropComponents.CollectSelectedObject(
            grid,
            TimberbornBurnDamageIdentity.ForEntity(blockObject.GetComponent<EntityComponent>().EntityId, NativeBurnTargetFamily.Crop),
            blockObject.Name,
            selectedObject.AllComponents,
            OccupiedCells(blockObject));
    }

    public TimberbornQaSelectedCropTarget? FindSelectedTarget(
        FireGrid grid,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> burnDamageTargets)
    {
        if (burnDamageTargets is null)
        {
            throw new ArgumentNullException(nameof(burnDamageTargets));
        }

        if (!_selectionService.IsAnythingSelected)
        {
            LastDiagnostics = TimberbornSelectedCropTargetDiagnostics.Empty with
            {
                SelectionState = "none",
            };
            return null;
        }

        SelectableObject selectedObject = _selectionService.SelectedObject ??
            throw new InvalidOperationException("Timberborn reports a selection but no selected object was available.");
        if (!selectedObject.TryGetComponent(out BlockObject blockObject))
        {
            LastDiagnostics = DescribeSelectedObject(
                grid,
                selectedObject,
                Array.Empty<TimberbornCellCoordinates>(),
                null,
                "missing_block_object",
                "Selected_Timberborn_object_is_not_block-backed.");
            throw new InvalidOperationException("Selected Timberborn object is not a block-backed crop or harvestable.");
        }

        var cells = OccupiedCells(blockObject);
        LastDiagnostics = DescribeSelectedObject(grid, selectedObject, cells, blockObject.Name, "selected", "");
        var selectedCellIndices = cells
            .Where(cell => cell.IsInside(grid))
            .Select(cell => grid.ToIndex(cell.X, cell.Y, cell.Z));

        try
        {
            TimberbornQaSelectedCropTarget target = ResolveSelectedTarget(grid, burnDamageTargets, selectedCellIndices);
            LastDiagnostics = LastDiagnostics with
            {
                SelectionState = "resolved",
            };
            return target;
        }
        catch (InvalidOperationException exception)
        {
            LastDiagnostics = LastDiagnostics with
            {
                SelectionState = "unresolved",
                FailureReason = exception.Message,
            };
            throw;
        }
    }

    public static TimberbornQaSelectedCropTarget ResolveSelectedTarget(
        FireGrid grid,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> burnDamageTargets,
        IEnumerable<int> selectedCellIndices)
    {
        if (burnDamageTargets is null)
        {
            throw new ArgumentNullException(nameof(burnDamageTargets));
        }

        if (selectedCellIndices is null)
        {
            throw new ArgumentNullException(nameof(selectedCellIndices));
        }

        HashSet<int> selectedCells = selectedCellIndices
            .Where(cellIndex => cellIndex >= 0 && cellIndex < grid.CellCount)
            .ToHashSet();
        if (selectedCells.Count == 0)
        {
            throw new InvalidOperationException("Selected Timberborn crop or harvestable has no occupied cells inside the fire grid.");
        }

        TimberbornBurnDamageTargetState selectedTarget = burnDamageTargets.Values
            .Where(TimberbornCropBurnTargetClassifier.IsCropOrHarvestable)
            .Where(target => target.OwnedCellIndices.Any(selectedCells.Contains))
            .OrderBy(static target => target.OwnedCellIndices.Count)
            .ThenBy(static target => target.TargetKey.StableId, StringComparer.Ordinal)
            .FirstOrDefault() ??
            throw new InvalidOperationException("Selected Timberborn object did not resolve to a registered crop or harvestable burn-damage target.");
        int cellIndex = selectedTarget.OwnedCellIndices
            .Where(selectedCells.Contains)
            .Min();
        (int x, int y, int z) = grid.FromIndex(cellIndex);

        return new TimberbornQaSelectedCropTarget(
            cellIndex,
            x,
            y,
            z,
            "selected_crop_target");
    }

    private static TimberbornCellCoordinates[] OccupiedCells(BlockObject blockObject) =>
        blockObject.PositionedBlocks.GetOccupiedCoordinates()
            .Select(static p => new TimberbornCellCoordinates(p.x, p.y, p.z))
            .ToArray();

    private static TimberbornSelectedCropTargetDiagnostics DescribeSelectedObject(
        FireGrid grid,
        SelectableObject selectedObject,
        TimberbornCellCoordinates[] cells,
        string? blockName,
        string state,
        string failure) =>
        TimberbornSelectedCropTargetDiagnostics.DescribeSelection(
            state,
            selectedObject.GetType().FullName ?? selectedObject.GetType().Name,
            selectedObject.Name,
            blockName,
            selectedObject.AllComponents,
            cells,
            grid,
            failure);
}
