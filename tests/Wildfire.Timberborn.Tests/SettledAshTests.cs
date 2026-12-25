using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Tests;

public sealed class SettledAshTests
{
    private static uint Ash(byte contamination = 0) =>
        new WildfireTransportFieldState(0, 0, 0, 2, contamination, false).Pack();

    [Fact]
    public void SparseDepositsKeepGridOrderAndDisappearWhenOnlySmokeRemains()
    {
        var service = new TimberbornAshFieldService();
        uint smoke = new WildfireTransportFieldState(1, 4, 7, 0, 3, false).Pack();
        var words = Enumerable.Repeat(smoke, 4097).ToArray();
        words[33] = Ash();
        words[231] = new WildfireTransportFieldState(0, 4, 0, 1, 0, true).Pack();
        words[2048] = Ash(3);
        words[^1] = Ash();

        Assert.Equal(4, service.SyncFromTransportFields(1, words).NewAshCellCount);
        Assert.Equal(new[] { 33, 231, 2048, 4096 }, service.Entries.Keys);
        Assert.Equal(WildfireAshQuality.Tainted, service.Entries[2048].Quality);
        Assert.Equal(WildfireAshQuality.Fertile, service.Entries[4096].Quality);
        Assert.True(service.Entries[231].IsActiveSource);
        Assert.Equal([new FireSimAshWashoutInput(33, 2), new(2048, 2), new(4096, 2)],
            service.WashoutCandidates);
        Assert.Equal([new TimberbornTaintedAshSoilPoisoningCandidate(2048, 2)], service.SoilCandidates);

        Array.Fill(words, smoke);
        service.SyncFromTransportFields(2, words);
        Assert.Empty(service.Entries);
        Assert.Empty(service.WashoutCandidates);
        Assert.Empty(service.SoilCandidates);
    }

    [Fact]
    public void RestoredWashoutOrderUsesTheLastValidVersionOfEachDeposit()
    {
        var service = new TimberbornAshFieldService();
        var entry = new TimberbornAshFieldEntry(7, WildfireAshQuality.Tainted, 1,
            TimberbornAshSourceKind.Tree, 1, 1, 2);
        service.RestoreSnapshot(10, new(2, [
            entry, entry with { CellIndex = 2, Strength = 3 },
            entry with { CellIndex = 3, IsActiveSource = true },
            entry with { Strength = 2 }, entry with { PersistenceVersion = 99 }
        ]));
        Assert.Equal([new FireSimAshWashoutInput(2, 3), new(7, 2)], service.WashoutCandidates);
        // Active sources can poison soil even while they cannot wash away.
        Assert.Equal([new TimberbornTaintedAshSoilPoisoningCandidate(2, 3), new(3, 1), new(7, 2)],
            service.SoilCandidates);
        service.Clear();
        Assert.Empty(service.WashoutCandidates);
        Assert.Empty(service.SoilCandidates);
    }

    [Fact]
    public void SavesKeepIndependentRowsInCellOrderAcrossRestoreRestAndReplacement()
    {
        var field = new TimberbornAshFieldService();
        var lookup = field.Entries;
        var entry = new TimberbornAshFieldEntry(2, WildfireAshQuality.Fertile, 1,
            TimberbornAshSourceKind.WorkedSoil, 1, 1, 2, 3, 3);
        var other = entry with { CellIndex = 0, Quality = WildfireAshQuality.Tainted };
        field.RestoreSnapshot(4, new(2, [
            entry, other, entry with { Strength = 2 }, entry with { PersistenceVersion = 99 }
        ]));
        var restored = field.SaveSnapshot();
        Assert.Equal([other with { UpdatedTick = 4 }, entry with { UpdatedTick = 4, Strength = 2 }],
            restored.Entries);

        var backend = new LandedAsh([Ash(3), 0, Ash()]);
        var step = new FireSimStepCoordinator(3, 1);
        FireSimStepCoordinator.StationarySequence? previous = null;
        for (int turn = 0; turn < 4; turn++)
        {
            step.StageSettledField(backend, 5);
            var words = step.SettledTransport(backend, step.CurrentTick, out var sequence);
            Assert.NotNull(sequence);
            if (turn > 0) Assert.True(sequence.SharesTransportWith(previous));
            previous = sequence;
            field.SyncSettledTransport(step.CurrentTick, words, 4, sequence);
            Assert.Same(lookup, field.Entries);
            Assert.Equal([0, 2], lookup.Keys);
            Assert.Equal([2], field.WorkedSoil);
            Assert.All(lookup.Values, row => Assert.Equal(step.CurrentTick, row.UpdatedTick));
            Assert.Equal(lookup.Values.ToArray(), field.SaveSnapshot().Entries);
            step.PlanSettledField(backend, snapshot => snapshot.Tick);
            step.Tick(backend);
        }

        var prior = field.SaveSnapshot();
        field.SyncFromTransportFields(8, [0, Ash(), 0], 5);
        Assert.Equal(1, Assert.Single(field.SaveSnapshot().Entries).CellIndex);
        field.Clear();
        Assert.Empty(field.SaveSnapshot().Entries);
        Assert.Empty(lookup);
        Assert.All(restored.Entries, row => Assert.Equal(4u, row.UpdatedTick));
        Assert.Equal([0, 2], prior.Entries.Select(row => row.CellIndex));
        Assert.All(prior.Entries, row => Assert.Equal(3u, row.UpdatedTick));
    }

    [Fact]
    public void CountsFollowTheWinningDepositsAcrossRestoreDecayAndReplacement()
    {
        var field = new TimberbornAshFieldService();
        var dose = new TimberbornAshFieldEntry(3, WildfireAshQuality.Fertile, 1,
            TimberbornAshSourceKind.WorkedSoil, 1, 1, 2, 5, 5);
        var summary = field.RestoreSnapshot(7, new(2, [
            dose with { Quality = WildfireAshQuality.Spent },
            dose with { CellIndex = 1, Quality = WildfireAshQuality.Spent },
            dose with { CellIndex = 2, Quality = WildfireAshQuality.Tainted, IsActiveSource = true },
            dose, dose with { PersistenceVersion = 99, Quality = WildfireAshQuality.Tainted }
        ]));
        Assert.Equal(TimberbornAshFieldSummary.Empty with
        {
            Tick = 7, FertileAshCellCount = 1, SpentAshCellCount = 1, TaintedAshCellCount = 1,
            GrowthCandidateCellCount = 1, GrowthSkippedTaintedCellCount = 1, PersistenceLoadCount = 1
        }, summary);
        Assert.Equal([3], field.WorkedSoil);
        field.SaveSnapshot();
        var waiting = summary with { Tick = 8, PersistenceSaveCount = 1 };
        Assert.Equal(waiting, field.Advance(8, 19));
        Assert.Equal(waiting with { Tick = 9, DecayedAshCellCount = 2 }, field.Advance(9, 20));
        Assert.Equal(TimberbornAshFieldSummary.Empty with
        {
            Tick = 10, TaintedAshCellCount = 1, GrowthSkippedTaintedCellCount = 1,
            PersistenceLoadCount = 1, PersistenceSaveCount = 1
        }, field.SyncFromTransportFields(10, [0, 0, Ash(1), 0], 20));
        Assert.Empty(field.WorkedSoil);
        field.Clear();
        Assert.Equal(TimberbornAshFieldSummary.Empty with
        {
            Tick = 11, PersistenceLoadCount = 1, PersistenceSaveCount = 1
        }, field.Advance(11, 20));
    }

    [Fact]
    public void BurningAshReachesSoilBeforeItCanWashAway()
    {
        var field = new TimberbornAshFieldService();
        var service = new TimberbornTaintedAshSoilPoisoningService();
        var soil = field.SoilCandidates;
        var fire = new WildfireTransportFieldState(0, 4, 0, 2, 1, true);
        var clean = fire with { AshContamination = 0, Source = false };
        field.SyncFromTransportFields(1, [clean.Pack(), fire.Pack()]);

        Assert.Equal([new TimberbornTaintedAshSoilPoisoningCandidate(1, 2)], soil);
        Assert.Equal(0, Assert.Single(field.WashoutCandidates).CellIndex);
        Assert.Equal(service.Apply(1, field.Entries), service.ApplyCandidates(1, soil));

        field.SyncFromTransportFields(2, [clean.Pack(), clean.Pack()]);
        Assert.Empty(soil);
        Assert.Equal(2, field.WashoutCandidates.Count);
        Assert.Equal(TimberbornTaintedAshSoilPoisoningSummary.Empty, service.ApplyCandidates(2, soil));
    }

    [Fact]
    public void RestFloodAndRecoveryMatchFullSyncIncludingAgesAndWashout()
    {
        var backend = new LandedAsh([Ash(3), 0, Ash()]);
        var step = new FireSimStepCoordinator(3, 1);
        var model = new TimberbornAshFieldService();
        var reference = new TimberbornAshFieldService();
        var published = model.Entries;

        void Compare(int day, bool flood = false)
        {
            step.StageSettledField(backend, 5);
            uint tick = step.CurrentTick;
            var transport = step.SettledTransport(backend, tick, out var sequence);
            Assert.NotNull(sequence);
            Assert.Equal(reference.SyncFromTransportFields(tick, backend.Words, day),
                model.SyncSettledTransport(tick, transport, day, sequence));
            Assert.Same(published, model.Entries);
            var soil = reference.Entries.Values
                .Where(e => e.Quality == WildfireAshQuality.Tainted && e.Strength > 0)
                .Select(e => new TimberbornTaintedAshSoilPoisoningCandidate(e.CellIndex, e.Strength));
            Assert.Equal(soil, model.SoilCandidates);
            Assert.Equal(reference.WashoutCandidates, model.WashoutCandidates);
            Assert.Equal(reference.Entries.ToArray(), published.ToArray());
            Assert.Equal(reference.SaveSnapshot().Entries, model.SaveSnapshot().Entries);
            step.PlanSettledField(backend, snapshot => snapshot.Tick);
            if (flood) step.RegisterChange(new(0, SetWater: 2));
            step.Tick(backend);
        }

        Compare(3);
        Compare(4, flood: true);
        Assert.Equal(1, reference.ApplyDayDecay(1, 18).DecayedAshCellCount);
        Assert.Equal(1, model.ApplyDayDecay(1, 18).DecayedAshCellCount);
        Compare(18);
        Assert.Equal(18, published[2].UpdatedDayNumber);
        Assert.Equal(3, published[0].UpdatedDayNumber);

        // Reload a different index without a backend change. Even the same
        // stationary sequence must then rebuild from the transport plane.
        model.RestoreSnapshot(3, new(2, [published[0]]));
        reference.RestoreSnapshot(3, new(2, [published[0]]));
        Compare(19);
        Assert.Equal(19, published[2].CreatedDayNumber);
        model.Clear();
        reference.Clear();
        Compare(20);
        Assert.Equal(2, model.LastSummary.NewAshCellCount);

        step.InvalidateSettledField();
        backend.Words[2] = 0;
        backend.Words[1] = Ash(1);
        Compare(21);
        Assert.Equal(new[] { 0, 1 }, published.Keys);
        Assert.Equal(1, model.LastSummary.NewAshCellCount);
        step.InvalidateSettledField();
        backend.Words[2] = Ash();
        Compare(22);
        Assert.Equal(22, published[2].UpdatedDayNumber);
        Assert.Equal(20, published[0].CreatedDayNumber);
    }

    private sealed class LandedAsh(uint[] words) : IFireSimColdEditBackend
    {
        private ushort _first = PackedCell.SetTerrain(0, 1);
        private CellDelta _change;
        public uint[] Words => words;
        public FireGrid SnapshotGrid => new(words.Length, 1, 1);
        public FireSimParameters SnapshotParameters => FireSimParameters.Default;
        public uint SnapshotSeed => 17;
        public FireSimSnapshotBuffers ReadSnapshotBuffers()
        {
            var result = FireSimSnapshotBuffers.Allocate(words.Length);
            Array.Fill(result.Cells, PackedCell.SetTerrain(0, 1));
            result.Cells[0] = _first;
            words.CopyTo(result.TransportFields, 0);
            return result;
        }
        public void CompleteRest(uint tick) { }
        public void CompleteColdEdit(uint tick, int count, int materials) => _first = _change.NewCell;
        public void ResetDeltaCounter(uint tick) { }
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes)
        {
            var change = Assert.Single(changes);
            _change = new(change.CellIndex, _first, PackedCell.SetWater(_first, change.SetWater!.Value));
        }
        public void Simulate(uint tick) => throw new NotSupportedException();
        public CellDelta[] ReadDeltas(uint tick) => [_change];
        public void SwapBuffers(uint tick) => throw new NotSupportedException();
    }
}
