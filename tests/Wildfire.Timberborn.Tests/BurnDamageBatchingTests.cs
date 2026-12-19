using Wildfire.Core;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed class BurnDamageBatchingTests
{
    private static readonly FireGrid Grid = new(1, 1, 3);
    private static readonly TimberbornBurnDamageTargetKey Key = new("pine-batching");

    [Fact]
    public void DistinctSlotExhaustionHasSameDamageTogetherOrAcrossTicks()
    {
        var together = Create();
        var separate = Create();
        var losses = Enumerable.Range(0, 3).Select(cell => Loss(cell, 8)).ToArray();
        together.ApplyDamage(3, losses);
        for (int i = 0; i < losses.Length; i++) separate.ApplyDamage((uint)i + 1, [losses[i]]);

        Assert.Equal(24, separate.States[Key].DamageTaken);
        Assert.Equal(separate.States[Key].DamageTaken, together.States[Key].DamageTaken);
        Assert.Equal(1, together.LastApplySummary.PersistenceWriteCount);
        Assert.Equal(0, together.LastApplySummary.DuplicateCellSuppressedCount);
    }

    [Fact]
    public void RepeatedCellReportsDoNotSpendAnotherCellsDamage()
    {
        var service = Create();
        var result = service.ApplyDamage(1, [Loss(0, 3), Loss(0, 3), Loss(1, 5), Loss(1, 5)]);
        Assert.Equal(8, service.States[Key].DamageTaken);
        Assert.Equal(2, result.DuplicateCellSuppressedCount);
        Assert.Equal(1, result.DamageAppliedTargetCount);
    }

    [Fact]
    public void SummedCellsStillClampAtBodyCapacityAndDoNotApplyAgainAfterExhaustion()
    {
        var service = Create();
        var result = service.ApplyDamage(1, [Loss(0, 15), Loss(1, 15), Loss(2, 15)]);
        Assert.Equal(24, result.TotalDamageApplied);
        Assert.Equal(0, service.ApplyDamage(2, [Loss(0, 1)]).TotalDamageApplied);
    }

    [Fact]
    public void RepeatedDamageReadsKeepOnlyIdenticalValuesAcrossHitsRestoreAndReplacement()
    {
        var source = new TimberbornDamageReadings();
        var service = Create();
        var intact = source.Capture(service);
        Assert.Same(intact, source.Capture(service));
        service.ApplyDamage(7, [Loss(0, 3)]);
        var hit = source.Capture(service);
        Assert.Equal(0, Assert.Single(intact.BurnDamageStates).DamageTaken);
        Assert.Equal(3, Assert.Single(hit.BurnDamageStates).DamageTaken);
        Assert.Equal(TimberbornWildfirePersistenceCodec.CaptureConsequences(service).BurnDamageStates,
            hit.BurnDamageStates);
        Assert.Same(hit, source.Capture(service));

        service.RestoreState([service.CaptureState().Single() with { LastDamagedTick = 8 }]);
        var restored = source.Capture(service);
        Assert.Equal(7u, Assert.Single(hit.BurnDamageStates).LastDamagedTick);
        Assert.Equal(8u, Assert.Single(restored.BurnDamageStates).LastDamagedTick);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<TimberbornBurnDamagePersistenceEntry>)restored.BurnDamageStates).Clear());

        var replacement = Create(new("new-pine"));
        var original = source.Capture(Create());
        var changed = source.Capture(replacement);
        Assert.Equal("new-pine", Assert.Single(changed.BurnDamageStates).TargetKey);
        Assert.Equal(Key.StableId, Assert.Single(original.BurnDamageStates).TargetKey);
        Assert.Same(changed, source.Capture(replacement));
        Assert.True(replacement.RemoveTarget(new("new-pine")));
        Assert.Empty(source.Capture(replacement).BurnDamageStates);
        Assert.Single(changed.BurnDamageStates);
    }

    [Fact]
    public void IndependentReadersSeeWritesEvenIfAnotherReaderAlreadyCapturedThem()
    {
        var service = Create();
        var first = new TimberbornDamageReadings();
        var second = new TimberbornDamageReadings();
        var intact = first.Capture(service);
        var untouched = second.Capture(service);
        var revision = service.CurrentDamageRevision;
        service.ApplyDamage(1, []);
        Assert.Same(revision, service.CurrentDamageRevision);
        Assert.Same(intact, first.Capture(service));

        service.ApplyDamage(2, [Loss(0, 3), Loss(1, 4)]);
        var damaged = second.Capture(service);
        Assert.Equal(7, Assert.Single(damaged.BurnDamageStates).DamageTaken);
        Assert.Equal(damaged.BurnDamageStates, first.Capture(service).BurnDamageStates);

        // Reset the same key and count. Neither the previous hit nor a retired
        // reader's version may leak through the replacement.
        service.RegisterTargets(Grid, [new(Key, "Pine", [new TimberbornCellCoordinates(0, 0, 1)])]);
        Assert.Equal(intact.BurnDamageStates, first.Capture(service).BurnDamageStates);
        Assert.Equal(untouched.BurnDamageStates, second.Capture(service).BurnDamageStates);
        Assert.Equal(7, Assert.Single(damaged.BurnDamageStates).DamageTaken);
    }

    [Fact]
    public void RestoringEqualDamagePreservesRowsButLaterWritesRemainVisible()
    {
        var service = Create();
        service.ApplyDamage(3, [Loss(0, 2)]);
        var reader = new TimberbornDamageReadings();
        var before = reader.Capture(service);
        service.RestoreState(service.CaptureState());
        Assert.Same(before, reader.Capture(service));
        Assert.True(service.SuspendTarget(Key));
        Assert.Same(before, reader.Capture(service));
        service.RestoreState([service.CaptureState().Single() with { DamageTaken = 1 }]);
        Assert.Equal(1, Assert.Single(reader.Capture(service).BurnDamageStates).DamageTaken);
        Assert.Equal(2, Assert.Single(before.BurnDamageStates).DamageTaken);
    }

    private static TimberbornBurnDamageService Create() => Create(Key);

    private static TimberbornBurnDamageService Create(TimberbornBurnDamageTargetKey key)
    {
        var descriptor = new TimberbornBurnDamageDescriptor("Pine", TimberbornBurnDamageTargetKind.Tree,
            TimberbornBurnMaterialKind.Wood, resourceYields: [new("Log", 2)]);
        var service = new TimberbornBurnDamageService(new([descriptor]));
        service.RegisterTargets(Grid, [new(key, "Pine", Enumerable.Range(0, 3)
            .Select(z => new TimberbornCellCoordinates(0, 0, z)).ToArray())]);
        return service;
    }

    private static TimberbornFireCellDeltaDecision Loss(int cell, int amount) =>
        TimberbornFireCellDeltaDecision.FromDelta(new CellDelta(cell,
            PackedCell.Pack(amount, 10, 3, 0, 1, 1), PackedCell.Pack(0, 10, 3, 0, 1, 1)));
}
