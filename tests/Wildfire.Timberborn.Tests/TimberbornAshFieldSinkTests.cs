using Wildfire.Core;
using static Wildfire.Core.Tests.TimberbornBurnDamageTestStateProvider;

namespace Wildfire.Core.Tests;

public sealed class TimberbornAshFieldSinkTests
{
    [Fact]
    public void EachFuelLossReportsItsSourceAndGroundSeparatelyWithoutCreatingDeposits()
    {
        var damage = new TimberbornBurnDamageTestStateProvider([
            State("wood", "Pine", TimberbornBurnDamageTargetKind.Tree, 10, 1, ownedCellIndices: [0, 1])
                with { MaterialKind = TimberbornBurnMaterialKind.Wood },
            State("storage", "Warehouse", TimberbornBurnDamageTargetKind.Storage, 10, 1, ownedCellIndices: [2])
                with { AccountedResourceIds = ["Plank", "Toxic"] },
            State("paper", "Mill", TimberbornBurnDamageTargetKind.Structure, 10, 1, ownedCellIndices: [3])
                with { AccountedResourceIds = ["Paper"] },
            State("bridge", "Bridge", TimberbornBurnDamageTargetKind.Structure, 10, 1, ownedCellIndices: [4]),
            State("waste", "BadwaterTank", TimberbornBurnDamageTargetKind.Storage, 10, 1, ownedCellIndices: [5]),
            State("cold", "Cabin", TimberbornBurnDamageTargetKind.Structure, 10, 0, ownedCellIndices: [6]),
        ], [AppliedEvent("cold", "Cabin", 6, 0, 0, 10, 42)]);
        var catalog = new TimberbornResourceFuelCatalog([new("Toxic", 1, 1, false, true, true)]);
        var field = new TimberbornAshFieldService();
        var observed = new List<int>();
        var sink = new TimberbornAshFieldSink(damage, field, catalog, cell =>
        {
            observed.Add(cell);
            return cell is 1 or 2;
        });

        // The zero-damage event is observed, but contributes no ash. Missing owners
        // and unchanged or increasing fuel never request a soil reading.
        var report = sink.ApplyConsequences(42, [
            Loss(0), Loss(1), Loss(2), Loss(3), Loss(4), Loss(5), Loss(6), Loss(7),
            Loss(1) with { NewFuel = 1 }, Loss(2) with { NewFuel = 2 }
        ]);

        Assert.Equal([0, 1, 2, 3, 4, 5, 6], observed);
        Assert.Equal(TimberbornAshFieldSummary.Empty with
        {
            Tick = 42,
            SourceEventCount = 6,
            ContaminatedBurnSourceCellCount = 2,
            ContaminatedAffectedCellCount = 2,
            FertileAshCellCount = 2,
            GrowthCandidateCellCount = 2,
            TaintedAshCellCount = 3,
            GrowthSkippedTaintedCellCount = 3,
            SpentAshCellCount = 1,
        }, report);
        Assert.Equal(TimberbornAshFieldSummary.Empty with { Tick = 43 }, sink.ApplyConsequences(43, []));
        Assert.Empty(field.Entries);
        Assert.Equal(TimberbornAshFieldSummary.Empty, field.LastSummary);
    }

    private static TimberbornFireCellDeltaDecision Loss(int cell) => new() { CellIndex = cell, OldFuel = 1 };
}
