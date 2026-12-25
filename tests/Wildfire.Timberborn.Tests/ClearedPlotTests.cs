using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class ClearedPlotTests
{
    private static uint Ash(byte units, byte taint = 0) =>
        (WildfireTransportFieldState.Empty with { Ash = units, AshContamination = taint }).Pack();

    [Fact]
    public void OnlyAbandonedWorkedPlotsLoseTheirDoseAndSoilOverlay()
    {
        var field = new TimberbornAshFieldService();
        foreach (int index in new[] { 0, 1, 2, 4 }) field.RecordApplication(index);
        field.SyncFromTransportFields(7, [Ash(1), Ash(1), Ash(1), Ash(2), Ash(1, 4)], 3);
        var queue = new Queue();
        var visits = new List<int>();
        field.QueueClearedPlots(queue, 7, index =>
        {
            visits.Add(index);
            return index == 0 || index == 1; // native planting plan or remaining plant
        });
        Assert.Equal([0, 1, 2], visits);
        Assert.Equal([new FireSimChange(2, RemoveAsh: 1)], queue.Changes);
        Assert.Equal([0, 1, 2], field.WorkedSoil);
        field.SyncFromTransportFields(8, [Ash(1), Ash(1), 0, Ash(2), Ash(1, 4)], 3);
        Assert.Equal([0, 1], field.WorkedSoil);
        Assert.False(field.TryGetEntry(2, out _));
        Assert.True(field.CanAcceptFertileAsh(2, 1));

        var view = new TimberbornGpuFieldRendererPresentation(new object(), new object(), 5, 1, 1)
            { WorkedSoil = field.WorkedSoil };
        var mesh = AshOverlayGeometry.Build(view, .02f, debug: false);
        Assert.Equal(8, mesh.Layers.Count(layer => layer.x == 1));
        Assert.All(mesh.Vertices.Skip(4), vertex => Assert.True(vertex.x <= 2));
    }

    [Fact]
    public void ReloadAndRetryDropJustOneDoseAndKeepTheAgeOfLooseFallout()
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.SyncFromTransportFields(37, [Ash(3), 0], 5);
        var queue = new Queue();
        field.QueueClearedPlots(queue, 37, _ => false);
        field.QueueClearedPlots(queue, 37, _ => false);
        Assert.Equal(new FireSimChange(0, RemoveAsh: 1), Assert.Single(queue.Changes));

        var saved = OwnedMaterialPersistenceTests.Fixture();
        var material = saved.OwnedMaterial!;
        var simulation = material.CaptureSimulation() with { TransportFields = [Ash(3), 0], PendingChanges = queue.Changes.ToArray() };
        saved = saved with { AshField = field.SaveSnapshot(), OwnedMaterial = new(simulation, material.Bindings, material.History) };
        var copy = TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(saved));
        var loaded = new TimberbornAshFieldService();
        TimberbornWildfirePersistenceCodec.RestoreAshState(loaded, copy, 10);
        loaded.QueueClearedPlots(queue, 37, _ => false);
        Assert.Single(queue.Changes);
        foreach (var model in new[] { field, loaded })
        {
            model.SyncFromTransportFields(38, [Ash(2), 0], 10);
            Assert.Empty(model.WorkedSoil);
            Assert.Equal(2, model.Entries[0].LooseStrength);
            Assert.Equal(5, model.Entries[0].UpdatedDayNumber);
            Assert.Equal(1, model.ApplyDayDecay(38, 20).DecayedAshCellCount);
        }
    }

    [Fact]
    public void ReplacingOneWorkedPlotWithAnotherInvalidatesThePreviousOverlay()
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.RecordApplication(1);
        field.SyncFromTransportFields(7, [Ash(1), Ash(2), 0], 5);
        var previous = field.WorkedSoil;

        field.QueueClearedPlots(new Queue(), 7, cell => cell == 0);
        field.RecordApplication(2);
        field.SyncFromTransportFields(8, [Ash(1), Ash(1), Ash(1)], 5);
        Assert.Equal([0, 1], previous);
        Assert.Equal([0, 2], field.WorkedSoil);
        Assert.Equal(1, field.Entries[1].LooseStrength);
    }

    [Fact]
    public void AlreadyDueDecayConsumesTheDoseOnce()
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.SyncFromTransportFields(7, [Ash(3)], 5);
        var queue = new Queue();
        new TimberbornAshFieldSynchronizer(field).QueueDayDecay(queue, 7, 20);
        field.QueueClearedPlots(queue, 7, _ => false);
        Assert.Equal(new FireSimChange(0, RemoveAsh: 1), Assert.Single(queue.Changes));
        field.SyncFromTransportFields(8, [Ash(2)], 20);
        Assert.Empty(field.WorkedSoil);
        Assert.Equal(2, field.Entries[0].LooseStrength);
        Assert.Equal(20, field.Entries[0].UpdatedDayNumber);
    }

    private sealed class Queue : ITimberbornFireChangeQueue
    {
        internal readonly List<FireSimChange> Changes = new();
        public int RegisteredChangeCountSinceLastDispatch => Changes.Count;
        public void RegisterChange(FireSimChange change, string source, bool shouldLog = true) => Changes.Add(change);
        public void LogRegisteredChanges(string source, int count) => Assert.Equal(Changes.Count, count);
    }
}
