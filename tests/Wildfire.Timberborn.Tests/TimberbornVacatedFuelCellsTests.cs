using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TimberbornVacatedFuelCellsTests
{
    private static readonly FireGrid Grid = new(2, 1, 3);
    private static readonly TimberbornCellCoordinates Ground = new(0, 0, 0);
    private static readonly TimberbornCellCoordinates Canopy = new(0, 0, 1);

    [Fact]
    public void HarvestRetiresTrunkAndCanopyWithoutResettingHeatWaterOrTransport()
    {
        TimberbornVacatedFuelCells pending = new();
        RecordingQueue queue = new();
        pending.Add([Ground, Canopy]);
        pending.Flush(Grid, [new TimberbornTerrainAdapter().CreateSource(0, 0, 0, true)], queue);

        Assert.Equal(2, queue.Changes.Count);
        foreach (var change in queue.Changes)
        {
            Assert.Equal((byte)0, change.SetFuel);
            Assert.Equal((byte)0, change.SetFlammability);
            Assert.Equal((byte)0, change.SetBurningLevel);
            Assert.Null(change.SetCell);
            Assert.Null(change.SetHeat);
            Assert.Null(change.SetWater);
            Assert.Null(change.SetAsh);
            Assert.Null(change.SetSmoke);
        }
        Assert.Equal((byte)1, queue.Changes.Single(c => c.CellIndex == 0).SetTerrain);
        Assert.Equal((byte)0, queue.Changes.Single(c => c.CellIndex == 2).SetTerrain);
        Assert.False(pending.HasPending);
    }

    [Fact]
    public void RemainingLogsProtectMaterialUntilNativeStackIsEmptied()
    {
        TimberbornVacatedFuelCells pending = new();
        RecordingQueue queue = new();
        pending.Add([Canopy]);
        pending.Flush(Grid, [new TimberbornResourceAdapter().CreateStockpileResourceSource(0, 0, 1, "Log")], queue);
        Assert.Empty(queue.Changes);
        pending.Add([Canopy]); // GoodStackDisabled supplies the second native notification.
        pending.Flush(Grid, [], queue);
        Assert.Single(queue.Changes);
    }

    [Fact]
    public void OtherTreesAndBuildingsAreNeitherClearedNorRefueled()
    {
        TimberbornVacatedFuelCells pending = new();
        RecordingQueue queue = new();
        pending.Add([Ground, Canopy]);
        pending.Flush(Grid,
            [new TimberbornResourceAdapter().CreateTreeSource(0, 0, 0),
             new TimberbornBuildingAdapter().CreateWoodLikeSource(0, 0, 1)], queue);
        Assert.Empty(queue.Changes);
    }

    [Fact]
    public void RepeatedNotificationsCoalesceAndUnchangedTicksDoNotReplay()
    {
        TimberbornVacatedFuelCells pending = new();
        RecordingQueue queue = new();
        pending.Add([Ground, Ground]);
        pending.Add([Ground]);
        pending.Flush(Grid, [], queue);
        pending.Flush(Grid, [], queue);
        Assert.Single(queue.Changes);
    }

    private sealed class RecordingQueue : ITimberbornFireChangeQueue
    {
        internal List<FireSimChange> Changes { get; } = new();
        public int RegisteredChangeCountSinceLastDispatch => Changes.Count;
        public void LogRegisteredChanges(string source, int count) { }
        public void RegisterChange(FireSimChange change, string source, bool shouldLog = true) => Changes.Add(change);
    }

    [Fact]
    public void NativeRetirementIsQueuedBeforeTheActualSimulatorTick()
    {
        var simulator = new TickProbe();
        using var system = new TimberbornFireSystem(simulator);
        TimberbornVacatedFuelCells pending = new();
        pending.Add([Ground]);
        system.PrepareNativeInputs = () => pending.Flush(Grid, [], system);
        system.Tick();
        Assert.Equal((byte)0, Assert.Single(simulator.AtTick).SetFuel);
    }

    private sealed class TickProbe : IGpuFireSimulator
    {
        public int Width => Grid.Width;
        public int Height => Grid.Height;
        public int Depth => Grid.Depth;
        private readonly List<FireSimChange> _queued = new();
        internal FireSimChange[] AtTick { get; private set; } = [];
        public void RegisterChange(FireSimChange change) => _queued.Add(change);
        public GpuFireStepResult Tick()
        {
            AtTick = _queued.ToArray();
            return new([], 1);
        }
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();
    }
}
