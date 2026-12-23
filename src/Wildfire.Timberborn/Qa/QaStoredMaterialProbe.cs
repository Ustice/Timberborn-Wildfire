using Wildfire.Core;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// Native discovery uses the building to rank targets. Once ordered, only
// the stock and the occupied cells participate in the command.
internal interface IStockedFootprint
{
    string TargetKey { get; }
    string TargetSpecId { get; }
    string GoodId { get; }
    int StockBefore { get; }
    IReadOnlyList<int> CellIndices { get; }
}

internal static class QaStoredMaterialProbe
{
    internal static TimberbornQaStoredMaterialStimulusResult Queue(string target, FireGrid grid,
        IReadOnlyList<IStockedFootprint> stocks, Func<string, int?, bool> allow, Action<FireSimChange> register)
    {
        if (stocks.Count == 0)
            throw new InvalidOperationException(
                $"No stocked stored-material inventory targets were found for QA target '{target}'. Run qa-adjust-inventory stored-materials first and keep the loaded save command-responsive.");

        // Heat each cell once, but report each inventory and good in the
        // order chosen by the game. The first one leads the command reply.
        var cells = stocks.SelectMany(stock => stock.CellIndices).Distinct().OrderBy(index => index).ToArray();
        if (!allow("qa_stored_material_stimulus", cells.Length))
            return new(target, QaIgnitionHeat, 0, Array.Empty<TimberbornQaStoredMaterialStimulusQueuedTarget>());

        foreach (int cell in cells)
            register(new FireSimChange(cell, SetHeat: QaIgnitionHeat));

        return new(target, QaIgnitionHeat, cells.Length, stocks.Select(stock => Receipt(grid, stock)).ToArray());
    }

    private static TimberbornQaStoredMaterialStimulusQueuedTarget Receipt(FireGrid grid, IStockedFootprint stock)
    {
        int first = stock.CellIndices[0];
        var (x, y, z) = grid.FromIndex(first);
        return new(stock.TargetKey, stock.TargetSpecId, stock.GoodId, stock.StockBefore,
            first, x, y, z, stock.CellIndices.Count);
    }
}
