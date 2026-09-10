using Timberborn.BlockSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly TimberbornVacatedFuelCells _vacatedTreeCells = new();

    internal void AttachNativeFireInputs(Func<IEnumerable<TimberbornCellSource>> observeSources)
    {
        var system = RequireFireSystem();
        system.PrepareNativeInputs = () =>
        {
            if (_vacatedTreeCells.HasPending)
                _vacatedTreeCells.Flush(system.RequireInitializedGrid(), observeSources(), system);
            PreparingFireTick?.Invoke(system);
        };
    }

    internal void QueueVacatedTreeCells(BlockObject block)
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || _fireSystem is null) return;
        var grid = _fireSystem.RequireInitializedGrid();
        _vacatedTreeCells.Add(TimberbornEntityComponentCells.OccupiedCoordinates(block)
            .Where(cell => TimberbornEntityComponentCells.IsInsideGrid(cell, grid))
            .Select(cell => new TimberbornCellCoordinates(cell.x, cell.y, cell.z)));
    }
}
