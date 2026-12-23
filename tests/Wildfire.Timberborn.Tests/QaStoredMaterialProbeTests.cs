namespace Wildfire.Core.Tests;

public sealed class QaStoredMaterialProbeTests
{
    private sealed record Stock(string TargetKey, string TargetSpecId, string GoodId, int StockBefore,
        IReadOnlyList<int> CellIndices) : IStockedFootprint;

    private static readonly FireGrid Grid = new(4, 3, 2);
    private static readonly Stock[] Stocks =
    [
        new("pile", "LargePile", "Explosives", 7, [14, 18]),
        new("pile", "LargePile", "Badwater", 3, [14, 18]),
        new("tank", "SmallTank", "Badwater", 9, [5, 14]),
    ];

    [Fact]
    public void HeatIsQueuedOncePerCellWhileReceiptsKeepEachInventoryAndGood()
    {
        var changes = new List<FireSimChange>();
        int checks = 0;
        bool Allow(string source, int? count)
        {
            checks++;
            Assert.Empty(changes);
            Assert.Equal("qa_stored_material_stimulus", source);
            Assert.Equal(3, count);
            return true;
        }

        var result = QaStoredMaterialProbe.Queue("all", Grid, Stocks, Allow, changes.Add);

        Assert.Equal(1, checks);
        Assert.Equal(new FireSimChange[] { new(5, SetHeat: 15), new(14, SetHeat: 15), new(18, SetHeat: 15) }, changes);
        Assert.Equal("all", result.Target);
        Assert.Equal(15, result.SetHeat);
        Assert.Equal(3, result.QueuedHeatChangeCount);
        Assert.Equal(new TimberbornQaStoredMaterialStimulusQueuedTarget[]
        {
            new("pile", "LargePile", "Explosives", 7, 14, 2, 0, 1, 2),
            new("pile", "LargePile", "Badwater", 3, 14, 2, 0, 1, 2),
            new("tank", "SmallTank", "Badwater", 9, 5, 1, 1, 0, 2),
        }, result.Targets);
    }

    [Fact]
    public void ARejectedChangeStopsTheBatchBeforeAnyLaterCell()
    {
        var attempted = new List<int>();
        void Register(FireSimChange change)
        {
            attempted.Add(change.CellIndex);
            if (change.CellIndex == 14) throw new InvalidOperationException("Queue rejected cell");
        }

        var error = Assert.Throws<InvalidOperationException>(() =>
            QaStoredMaterialProbe.Queue("all", Grid, Stocks, (_, _) => true, Register));
        Assert.Equal("Queue rejected cell", error.Message);
        Assert.Equal([5, 14], attempted);
    }

    [Fact]
    public void DisabledProbeQueuesNothingAndHasNoTargetToAnnounce()
    {
        var result = QaStoredMaterialProbe.Queue("all", Grid, Stocks, (_, _) => false,
            _ => throw new InvalidOperationException());
        Assert.Empty(result.Targets);
        Assert.Equal(0, result.QueuedHeatChangeCount);
        Assert.Equal("all", result.Target);
        Assert.Equal(15, result.SetHeat);
    }

    [Fact]
    public void MissingStockIsReportedBeforeAskingToQueueChanges()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            QaStoredMaterialProbe.Queue("explosive", Grid, [],
                (_, _) => throw new InvalidOperationException("Unexpected permission check"),
                _ => throw new InvalidOperationException("Unexpected heat input")));
        Assert.Contains("QA target 'explosive'", error.Message);
        Assert.Contains("qa-adjust-inventory stored-materials", error.Message);
    }
}
