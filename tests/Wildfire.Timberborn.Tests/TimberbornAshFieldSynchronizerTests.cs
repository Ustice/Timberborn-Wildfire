using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TimberbornAshFieldSynchronizerTests
{
    [Fact]
    public void OnlyCompleteTransportReadingsCanNarrowTheFalloutLayers()
    {
        RecordingTransportSimulator simulator = new() { Width = 2, Height = 3, Depth = 5 };
        TimberbornFireSystem system = new(simulator);
        TimberbornAshFieldSynchronizer sync = new(new TimberbornAshFieldService());
        Assert.Null(sync.FalloutLayers);

        uint[] field = new uint[30];
        field[11] = Ash(1);
        field[18] = Ash(2, contamination: 6);
        simulator.TransportFields = field;
        sync.Sync(system, 1, 1);
        Assert.Equal(new AshLayers(1, 3), sync.FalloutLayers);

        field[11] = 0;
        sync.Sync(system, 2, 1);
        Assert.Equal(new AshLayers(3, 1), sync.FalloutLayers);
        field[18] = 0;
        sync.Sync(system, 3, 1);
        Assert.Equal(new AshLayers(0, 0), sync.FalloutLayers);

        simulator.TransportFields = [];
        sync.Sync(system, 4, 1);
        Assert.Null(sync.FalloutLayers);
        simulator.TransportFields = [Ash(2)];
        sync.Sync(system, 4, 1);
        Assert.Null(sync.FalloutLayers);
        simulator.TransportFields = field;
        sync.Sync(system, 5, 1);
        sync.Clear();
        Assert.Null(sync.FalloutLayers);
    }

    [Fact]
    public void NewFertilePilesCanAgeBeforeOlderTaintedAshAndLogOncePerBatch()
    {
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);
        DecayQueue queue = new();
        ash.SyncFromTransportFields(1, [Ash(3, 5), 0, 0], 5);
        ash.SyncFromTransportFields(2, [Ash(3, 5), Ash(2), Ash(1)], 6);
        synchronizer.QueueDayDecay(queue, 2, 20);
        Assert.Empty(queue.Changes);
        Assert.Empty(queue.Reports);

        synchronizer.QueueDayDecay(queue, 2, 21);
        synchronizer.QueueDayDecay(queue, 2, 21);
        Assert.Equal([new FireSimChange(1, RemoveAsh: 1), new FireSimChange(2, RemoveAsh: 1)], queue.Changes);
        Assert.Equal(("ash_day_decay", 2), Assert.Single(queue.Reports));

        ash.SyncFromTransportFields(3, [Ash(3, 5), Ash(1), 0], 21);
        synchronizer.QueueDayDecay(queue, 3, 34);
        Assert.Single(queue.Reports);
        synchronizer.QueueDayDecay(queue, 3, 35);
        Assert.Equal(3, queue.Changes.Count);
        Assert.Equal(new FireSimChange(0, RemoveAsh: 1), queue.Changes[2]);
        Assert.Equal(("ash_day_decay", 1), queue.Reports[1]);
    }

    private sealed class DecayQueue : ITimberbornFireChangeQueue
    {
        public List<FireSimChange> Changes { get; } = [];
        public List<(string Source, int Count)> Reports { get; } = [];
        public int RegisteredChangeCountSinceLastDispatch => Changes.Count;

        public void RegisterChange(FireSimChange change, string source, bool shouldLog = true)
        {
            Assert.False(shouldLog);
            Assert.Equal("ash_day_decay", source);
            Changes.Add(change);
        }

        public void LogRegisteredChanges(string source, int count) => Reports.Add((source, count));
    }

    [Fact]
    public void RuntimeSynchronizationReadsTransportWithoutCapturingPersistence()
    {
        RecordingTransportSimulator simulator = new() { TransportFields = [Ash(2, contamination: 6)] };
        TimberbornFireSystem fireSystem = new(simulator);
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        synchronizer.Sync(fireSystem, tick: 9, dayNumber: 4);

        Assert.Equal(1, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out TimberbornAshFieldEntry entry));
        Assert.Equal(WildfireAshQuality.Tainted, entry.Quality);
        Assert.Equal(9u, entry.UpdatedTick);
        Assert.Equal(4, entry.UpdatedDayNumber);
    }

    [Fact]
    public void SameTickDoesNotReadAgainAndNextTickReplacesAshFromGpuState()
    {
        RecordingTransportSimulator simulator = new() { TransportFields = [Ash(2)] };
        TimberbornFireSystem fireSystem = new(simulator);
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        synchronizer.Sync(fireSystem, tick: 9, dayNumber: 4);
        simulator.TransportFields = [0u];
        synchronizer.Sync(fireSystem, tick: 9, dayNumber: 4);

        Assert.Equal(1, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out _));
        Assert.Equal(0, ash.LastSummary.GrowthAppliedGrowableCount);

        synchronizer.Sync(fireSystem, tick: 10, dayNumber: 4);

        Assert.Equal(2, simulator.TransportReadCount);
        Assert.False(ash.TryGetEntry(0, out _));
    }

    [Fact]
    public void MissingSystemAndEmptyObservationDoNotConsumeTick()
    {
        RecordingTransportSimulator simulator = new();
        TimberbornFireSystem fireSystem = new(simulator);
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        synchronizer.Sync(null, tick: 0, dayNumber: 1);
        synchronizer.Sync(fireSystem, tick: 0, dayNumber: 1);
        simulator.TransportFields = [Ash(1)];
        synchronizer.Sync(fireSystem, tick: 0, dayNumber: 1);

        Assert.Equal(2, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out _));
    }

    [Fact]
    public void ClearingLifecycleStateAllowsSameTickToBeReadAgain()
    {
        RecordingTransportSimulator simulator = new() { TransportFields = [Ash(1)] };
        TimberbornFireSystem fireSystem = new(simulator);
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        synchronizer.Sync(fireSystem, tick: 1, dayNumber: 1);
        ash.Clear();
        synchronizer.Clear();
        simulator.TransportFields = [Ash(3, contamination: 7)];
        synchronizer.Sync(fireSystem, tick: 1, dayNumber: 2);

        Assert.Equal(2, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out TimberbornAshFieldEntry entry));
        Assert.Equal(WildfireAshQuality.Tainted, entry.Quality);
        Assert.Equal(2, entry.UpdatedDayNumber);
    }

    [Fact]
    public void ReadFailurePropagatesAndDoesNotConsumeTick()
    {
        RecordingTransportSimulator simulator = new() { FailRead = true };
        TimberbornFireSystem fireSystem = new(simulator);
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        Assert.Throws<InvalidOperationException>(() => synchronizer.Sync(fireSystem, tick: 1, dayNumber: 1));
        simulator.FailRead = false;
        simulator.TransportFields = [Ash(1)];
        synchronizer.Sync(fireSystem, tick: 1, dayNumber: 1);

        Assert.Equal(2, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out _));
    }

    [Fact]
    public void InitializedSimulatorWithoutObservationCapabilityFailsClearly()
    {
        TimberbornFireSystem fireSystem = new(new SimulatorWithoutObservations());
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => synchronizer.Sync(fireSystem, tick: 1, dayNumber: 1));

        Assert.Contains("does not support transport field observations", exception.Message);
    }

    [Fact]
    public void UninitializedSystemDoesNotConsumeTick()
    {
        TimberbornFireSystem uninitialized = new(new UnusedSimulatorFactory());
        RecordingTransportSimulator simulator = new() { TransportFields = [Ash(1)] };
        TimberbornAshFieldService ash = new();
        TimberbornAshFieldSynchronizer synchronizer = new(ash);

        synchronizer.Sync(uninitialized, tick: 0, dayNumber: 1);
        synchronizer.Sync(new TimberbornFireSystem(simulator), tick: 0, dayNumber: 1);

        Assert.Equal(1, simulator.TransportReadCount);
        Assert.True(ash.TryGetEntry(0, out _));
    }

    private static uint Ash(byte amount, byte contamination = 0)
    {
        return new WildfireTransportFieldState(0, 0, 0, amount, contamination, Source: false).Pack();
    }

    private sealed class RecordingTransportSimulator : SimulatorWithoutObservations,
        ITimberbornTransportFieldReader,
        ITimberbornFireSimPersistenceState
    {
        public IReadOnlyList<uint> TransportFields { get; set; } = [];
        public int TransportReadCount { get; private set; }
        public bool FailRead { get; set; }

        public IReadOnlyList<uint> ReadTransportFields()
        {
            TransportReadCount++;
            if (FailRead)
            {
                throw new InvalidOperationException("Transport read failed.");
            }

            return TransportFields;
        }

        public TimberbornFireSimPersistenceSnapshot CaptureFireSimState()
        {
            throw new InvalidOperationException("Runtime ash synchronization must not capture save state.");
        }

        public void RestoreFireSimState(TimberbornFireSimPersistenceSnapshot snapshot) => throw new NotSupportedException();
    }

    private class SimulatorWithoutObservations : IGpuFireSimulator
    {
        public int Width { get; init; } = 1;
        public int Height { get; init; } = 1;
        public int Depth { get; init; } = 1;
        public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
        public GpuFireStepResult Tick() => throw new NotSupportedException();
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();
    }

    private sealed class UnusedSimulatorFactory : ITimberbornFireSimulatorFactory
    {
        public IGpuFireSimulator Create(
            FireGrid grid,
            ReadOnlySpan<ushort> initialCells,
            ReadOnlySpan<WildfireMaterialField> materialFields) => throw new NotSupportedException();
    }

}
