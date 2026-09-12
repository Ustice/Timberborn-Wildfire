namespace Wildfire.Core.Tests;

public sealed class ValidatedFireSimSnapshotTests
{
    [Fact]
    public void TransferCopiesBeforePublicationAndCannotExposeTheSameArraysTwice()
    {
        var input = FireSimSnapshotValidationTests.Valid();
        var transfer = ValidatedFireSimSnapshot.Create(input);
        input.Cells[0] = 15; input.TransportFields[0] = 99; input.CompanionFields[0] = 99;
        input.TargetIds[0] = 99; input.SlotIds[0] = 99;
        input.MaterialAuthority.KnownSlots[0] = new(99, 99);
        input.MaterialAuthority.Archives[0] = input.MaterialAuthority.Archives[0] with { PackedCell = 15 };
        input.PendingChanges[0] = new(0, AddHeat: 9);
        var taken = transfer.Take();
        Assert.Equal((ushort)0, taken.Cells[0]); Assert.Equal(0u, taken.TransportFields[0]);
        Assert.Equal(0u, taken.CompanionFields[0]); Assert.Equal(2u, taken.TargetIds[0]); Assert.Equal(21u, taken.SlotIds[0]);
        Assert.Equal(new FireSimMaterialIdentity(1, 11), taken.MaterialAuthority.KnownSlots[0]);
        Assert.Equal(0u, taken.MaterialAuthority.Archives[0].PackedCell);
        Assert.Equal(new FireSimChange(0, AddWater: 1), taken.PendingChanges[0]);
        FireSimSnapshotValidation.ValidateAndClone(taken);
        taken.Cells[0] = 8;
        Assert.Throws<InvalidOperationException>(transfer.Take);
    }

    [Fact]
    public void ConcurrentConsumersCannotReceiveTwoAliases()
    {
        var transfer = ValidatedFireSimSnapshot.Create(FireSimSnapshotValidationTests.Valid());
        int accepted = 0, rejected = 0;
        Parallel.For(0, 8, _ =>
        {
            try { transfer.Take(); Interlocked.Increment(ref accepted); }
            catch (InvalidOperationException) { Interlocked.Increment(ref rejected); }
        });
        Assert.Equal(1, accepted); Assert.Equal(7, rejected);
    }

    [Fact]
    public void IndependentCaptureValidatesOrdinaryBackendsAndRejectsReusedTransfers()
    {
        var input = FireSimSnapshotValidationTests.Valid();
        var ordinary = new Ordinary(input);
        var copy = FireSimSnapshotValidation.CaptureIndependent(ordinary);
        input.Cells[0] = 15;
        Assert.Equal((ushort)0, copy.Cells[0]);
        Assert.Throws<ArgumentException>(() => FireSimSnapshotValidation.CaptureIndependent(new Ordinary(input with { SlotIds = [] })));
        Assert.Throws<ArgumentException>(() => ValidatedFireSimSnapshot.Create(input with { SlotIds = [] }));
        var transferring = new Transferring(ValidatedFireSimSnapshot.Create(copy));
        var result = FireSimSnapshotValidation.CaptureIndependent(transferring);
        Assert.Equal(copy.Cells, result.Cells);
        Assert.Throws<InvalidOperationException>(() => FireSimSnapshotValidation.CaptureIndependent(transferring));
    }

    private sealed class Ordinary(FireSimSnapshot snapshot) : IFireSimSnapshotSimulator
    {
        public FireSimSnapshotCapability SnapshotCapability => FireSimSnapshotCapability.CompleteMaterialHistory;
        public FireSimSnapshot CaptureSnapshot() => snapshot;
    }
    private sealed class Transferring(ValidatedFireSimSnapshot transfer) : IFireSimValidatedSnapshotSimulator
    {
        public FireSimSnapshotCapability SnapshotCapability => FireSimSnapshotCapability.CompleteMaterialHistory;
        public FireSimSnapshot CaptureSnapshot() => throw new InvalidOperationException("Ordinary capture must not be used.");
        public ValidatedFireSimSnapshot CaptureValidatedSnapshot() => transfer;
    }
}
