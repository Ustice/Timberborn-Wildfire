using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class AshPersistenceReconciliationTests
{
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
