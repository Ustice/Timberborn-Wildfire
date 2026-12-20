using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class AshPersistenceReconciliationTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void OwnedRestoreUsesSavedSimulatorTickAndAuthoritativeAsh(byte amount)
    {
        uint transport = new WildfireTransportFieldState(0, 0, 0, amount, 0, false).Pack();
        var material = Wildfire.Timberborn.Tests.OwnedMaterialPersistenceTests.Fixture().OwnedMaterial!;
        var snapshot = SavedAsh([]) with
        {
            PersistenceVersion = 2, FireSim = null,
            OwnedMaterial = new(material.CaptureSimulation() with { Tick = 80, TransportFields = [transport, 0] },
                material.Bindings, material.History),
        };
        TimberbornAshFieldService restored = new();
        TimberbornWildfirePersistenceCodec.RestoreAshState(restored, snapshot, dayNumber: 9);
        if (amount == 0) Assert.Empty(restored.SaveSnapshot().Entries);
        else
        {
            var entry = Assert.Single(restored.SaveSnapshot().Entries);
            Assert.Equal(amount, entry.Strength); Assert.Equal(80u, entry.UpdatedTick);
            Assert.Equal(10u, entry.CreatedTick); Assert.Equal(5, entry.UpdatedDayNumber);
        }
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(1, 7)]
    public void TransportOwnsAmountAndQualityWhileSavedHistoryKeepsItsDecayClock(byte amount, byte contamination)
    {
        var snapshot = SavedAsh([new WildfireTransportFieldState(0, 0, 0, amount, contamination, false).Pack()]);
        TimberbornAshFieldService restored = new();
        TimberbornWildfirePersistenceCodec.RestoreAshState(restored, snapshot, dayNumber: 9);

        var entry = Assert.Single(restored.SaveSnapshot().Entries);
        Assert.Equal(amount, entry.Strength);
        Assert.Equal(contamination == 0 ? WildfireAshQuality.Fertile : WildfireAshQuality.Tainted, entry.Quality);
        Assert.Equal(10u, entry.CreatedTick);
        Assert.Equal(3, entry.CreatedDayNumber);
        Assert.Equal(5, entry.UpdatedDayNumber);
        Assert.Equal(80u, entry.UpdatedTick);
    }

    [Fact]
    public void ReloadBetweenDayDecayAndTheNextFireStepDoesNotAgeTheSurvivingAshTwice()
    {
        // A worked dose under two loose units and a slower, contaminated pile.
        static uint[] Tiles(byte clean, byte tainted) =>
        [
            (WildfireTransportFieldState.Empty with { Ash = clean }).Pack(),
            (WildfireTransportFieldState.Empty with { Ash = tainted, AshContamination = 5 }).Pack()
        ];
        var live = new TimberbornAshFieldService();
        live.RecordApplication(0);
        live.SyncFromTransportFields(36, Tiles(3, 3), 5);
        live.SyncFromTransportFields(37, Tiles(3, 3), 36);
        var queue = new List<FireSimChange>();
        live.ApplyDayDecay(37, 36, removal => queue.Add(new(removal.CellIndex,
            RemoveAsh: TimberbornAshFieldService.StrengthToAshUnits(removal.StrengthRemoved))));
        Assert.Equal([new FireSimChange(0, RemoveAsh: 2), new FireSimChange(1, RemoveAsh: 1)], queue.ToArray());

        var save = Wildfire.Timberborn.Tests.OwnedMaterialPersistenceTests.Fixture();
        var material = save.OwnedMaterial!;
        var simulation = material.CaptureSimulation() with { TransportFields = Tiles(3, 3), PendingChanges = queue.ToArray() };
        save = save with { AshField = live.SaveSnapshot(), OwnedMaterial = new(simulation, material.Bindings, material.History) };
        var copy = TimberbornWildfirePersistenceCodec.Decode(TimberbornWildfirePersistenceCodec.Encode(save));
        var loaded = new TimberbornAshFieldService();
        TimberbornWildfirePersistenceCodec.RestoreAshState(loaded, copy, 36);
        var restored = copy.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(simulation.PendingChanges, restored.PendingChanges);
        loaded.SyncFromTransportFields(37, restored.TransportFields, 36);
        Assert.Equal(live.SaveSnapshot().Entries, loaded.SaveSnapshot().Entries);
        loaded.ApplyDayDecay(37, 36, _ => Assert.Fail("Requeued a saved decay edit"));

        // Both simulations apply the same two queued edits on their next step.
        live.SyncFromTransportFields(38, Tiles(1, 2), 36);
        loaded.SyncFromTransportFields(38, Tiles(1, 2), 36);
        Assert.Equal(0, loaded.ApplyDayDecay(38, 36).DecayedAshCellCount);
        Assert.Equal(live.SaveSnapshot().Entries, loaded.SaveSnapshot().Entries);
        Assert.Empty(loaded.WorkedSoil);
        Assert.Equal(35, loaded.Entries[0].UpdatedDayNumber);
        Assert.Equal(35, loaded.Entries[1].UpdatedDayNumber);
        Assert.Equal(0, loaded.ApplyDayDecay(39, 49).DecayedAshCellCount);
        Assert.Equal(1, loaded.ApplyDayDecay(40, 50).DecayedAshCellCount);
    }

    [Fact]
    public void EmptyAuthoritativeTransportCannotResurrectSavedCollectibleAsh()
    {
        TimberbornAshFieldService restored = new();
        TimberbornWildfirePersistenceCodec.RestoreAshState(restored, SavedAsh([0]), dayNumber: 9);
        Assert.Empty(restored.SaveSnapshot().Entries);
    }

    [Fact]
    public void LegacySaveWithoutTransportKeepsItsSavedAshHistory()
    {
        TimberbornAshFieldService restored = new();
        TimberbornWildfirePersistenceCodec.RestoreAshState(restored, SavedAsh([]), dayNumber: 9);
        var entry = Assert.Single(restored.SaveSnapshot().Entries);
        Assert.Equal(3, entry.Strength);
        Assert.Equal(10u, entry.CreatedTick);
        Assert.Equal(5, entry.UpdatedDayNumber);
    }

    private static TimberbornWildfirePersistenceSnapshot SavedAsh(uint[] transport) =>
        TimberbornWildfirePersistenceSnapshot.Empty with
        {
            FireSim = new(1, 1, 1, 80, [0], transport),
            AshField = new(TimberbornAshFieldEntry.CurrentPersistenceVersion,
                [new(0, WildfireAshQuality.Fertile, 3, TimberbornAshSourceKind.Unknown,
                    10, 79, TimberbornAshFieldEntry.CurrentPersistenceVersion, 3, 5)]),
        };
}
