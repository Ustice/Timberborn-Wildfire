using Timberborn.SelectionSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

public sealed class TimberbornSelectedTreeTargetProvider : ITimberbornQaSelectedTreeTargetProvider
{
    private readonly EntitySelectionService _selectionService;

    public TimberbornSelectedTreeTargetProvider(EntitySelectionService selectionService)
    {
        _selectionService = selectionService ?? throw new ArgumentNullException(nameof(selectionService));
    }

    public TimberbornImportedFieldTarget FindSelectedTreeTarget(
        FireGrid grid,
        IReadOnlyList<TimberbornImportedFieldTarget> importedTargets)
    {
        if (importedTargets is null)
        {
            throw new ArgumentNullException(nameof(importedTargets));
        }

        if (!_selectionService.IsAnythingSelected)
        {
            throw new InvalidOperationException("No Timberborn entity is selected.");
        }

        SelectableObject selectedObject = _selectionService.SelectedObject ??
            throw new InvalidOperationException("Timberborn selection did not expose a selected object.");
        var selectedCells = TimberbornEntityComponentCells.OccupiedCoordinates(selectedObject)
            .Where(p => TimberbornEntityComponentCells.IsInsideGrid(p, grid))
            .Select(p => grid.ToIndex(p.x, p.y, p.z))
            .ToHashSet();
        return ResolveSelectedTree(selectedCells, importedTargets);
    }

    internal static TimberbornImportedFieldTarget ResolveSelectedTree(
        HashSet<int> selectedCells, IReadOnlyList<TimberbornImportedFieldTarget> importedTargets)
    {
        if (selectedCells.Count == 0)
            throw new InvalidOperationException("Selected Timberborn entity has no occupied cells inside the fire grid.");

        // Some saved worlds have no imported fields. Never substitute a nearby
        // tree or another material when the selection cannot be verified.
        TimberbornImportedFieldTarget? first = null;
        foreach (var target in importedTargets)
        {
            if (target.MaterialClass != WildfireMaterialClass.Tree || !selectedCells.Contains(target.CellIndex))
                continue;
            if (first is null || target.CellIndex < first.Value.CellIndex)
                first = target;
        }

        return first ?? throw new InvalidOperationException(
            "Selected Timberborn entity did not resolve to an imported tree cell.");
    }
}
