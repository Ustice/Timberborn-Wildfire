using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedDamageReductionTests
{
    private static readonly TimberbornBurnDamageTargetKey A = new("house-a");
    private static readonly TimberbornBurnDamageTargetKey B = new("house-b");

    [Fact]
    public void InterleavedHitsChooseTheStrongestSingleLossAndPublishInFirstHitOrder()
    {
        var damage = Houses();
        var result = damage.ApplyOwnedDamage(7,
            [Hit(A, 0, 0), Hit(B, 1, 2), Hit(A, 2, 2), Hit(B, 3, 2), Hit(A, 0, 2), Hit(B, 5, 3)], 1);

        Assert.Equal(new TimberbornBurnDamageApplySummary(7, 7, 5, 5, 0, 1, 2, 11, 2), result);
        var events = damage.LastAppliedEventsByTargetKey;
        Assert.Equal([B, A], events.Keys);
        Assert.Equal(5, events[B].SourceCellIndex);
        Assert.Equal(0, events[A].SourceCellIndex);
        damage.ApplyOwnedDamage(8, [Hit(A, 0, 0)], 0);
        Assert.Empty(damage.LastAppliedEventsByTargetKey);
        Assert.Equal(2, events.Count);
    }

    [Fact]
    public void LegacyReportsCountUnmappedHitsAndKeepOnlyTheStrongestLossPerCell()
    {
        var damage = Houses();
        var result = damage.ApplyDamage(9, [
            Hit(B, 0, 1).Decision, Hit(A, 0, 4).Decision, Hit(A, 1, 2).Decision,
            Hit(B, 2, 1).Decision, Hit(A, 2, 1).Decision, Hit(A, 1, 0).Decision]);

        Assert.Equal(new TimberbornBurnDamageApplySummary(9, 6, 5, 3, 2, 1, 2, 6, 2), result);
        Assert.Equal(4, damage.States[A].DamageTaken);
        Assert.Equal(2, damage.States[B].DamageTaken);
    }

    [Fact]
    public void MissingLastOwnerRejectsAllHitsBeforeChangingTheLedger()
    {
        var damage = Houses();
        var prior = damage.ApplyOwnedDamage(3, [Hit(A, 0, 1)], 0);
        var receipts = damage.LastAppliedEventsByTargetKey;
        Assert.Throws<InvalidOperationException>(() => damage.ApplyOwnedDamage(4,
            [Hit(A, 0, 3), Hit(B, 1, 1), Hit(new("missing"), 2, 1)], 0));
        Assert.Same(prior, damage.LastApplySummary);
        Assert.Same(receipts, damage.LastAppliedEventsByTargetKey);
        Assert.Equal(1, damage.States[A].DamageTaken);
        Assert.Equal(0, damage.States[B].DamageTaken);
    }

    [Fact]
    public void DamageScratchSpaceScalesWithBodiesInsteadOfSlotCount()
    {
        var damage = Houses();
        var rows = Enumerable.Range(0, 2048).Select(i => Hit(i % 2 == 0 ? A : B, i, 1)).ToArray();
        damage.ApplyOwnedDamage(1, rows, 0);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = damage.ApplyOwnedDamage(2, rows, 0);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(rows.Length, result.TotalDamageApplied);
        Assert.True(allocated < rows.Length * IntPtr.Size, $"Allocated {allocated} bytes for two owners");
    }

    private static TimberbornBurnDamageService Houses()
    {
        var profile = new TimberbornBurnDamageDescriptor("House", TimberbornBurnDamageTargetKind.Structure,
            TimberbornBurnMaterialKind.Constructed, constructionResources: [new("Log", 10000)]);
        var damage = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog([profile]));
        damage.RegisterTargets(new(2, 1, 1), [new(A, "House", [new(0, 0, 0)]), new(B, "House", [new(1, 0, 0)])]);
        return damage;
    }

    private static TimberbornOwnedBurnDecision Hit(TimberbornBurnDamageTargetKey owner, int cell, int loss) =>
        new(TimberbornFireCellDeltaDecision.FromDelta(new CellDelta(cell,
            PackedCell.Pack(7, 10, 3, 0, 1, 1), PackedCell.Pack(7 - loss, 10, 3, 0, 1, 1))),
            Guid.Empty, owner, NativeBurnTargetFamily.Structure);
}
