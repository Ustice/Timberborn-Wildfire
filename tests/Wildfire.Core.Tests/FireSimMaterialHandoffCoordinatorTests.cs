namespace Wildfire.Core.Tests;

public sealed partial class FireSimMaterialHandoffCoordinatorTests
{
    private static readonly FireSimMaterialIdentity A = new(1, 11), B = new(2, 21);
    private static FireSimMaterialDefinition Material(byte fuel) => new(WildfireMaterialClass.Tree, 7,
        WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, fuel, 2, 1);
    private static FireSimMaterialHandoffBatch Replace(uint token = 1) => new(token,
        [FireSimMaterialHandoffRequest.Fresh(0, A, B, Material(9))]);
    private static FireSimStepCoordinator Coordinator(int changeCapacity = 2) => new(2, changeCapacity, [A, default]);

    [Fact]
    public void FreshSlotsMergeInCanonicalOrderAcrossSeveralChangesBetweenSnapshots()
    {
        var step = Coordinator();
        var backend = new Backend();
        var first = step.CaptureSnapshot(backend).MaterialAuthority;
        first.KnownSlots[0] = B; // Published arrays are not the coordinator's cache.
        uint token = 0;
        void ReplaceOwner(FireSimMaterialIdentity next)
        {
            var prior = backend.Active;
            var material = Material(9);
            backend.Words = [0, prior.TargetId, prior.SlotId, 0, 0,
                next.TargetId, next.SlotId, material.PackedMaterial, material.CompanionMaterial, 1];
            var batch = new FireSimMaterialHandoffBatch(++token,
                [FireSimMaterialHandoffRequest.Fresh(0, prior, next, material)]);
            Assert.NotNull(step.TryHandoffMaterial(backend, batch, _ => { }));
            backend.Active = next;
        }

        ReplaceOwner(B);
        var middle = step.CaptureSnapshot(backend).MaterialAuthority;
        var archived = Assert.Single(middle.Archives);
        Assert.Equal(A, archived.Identity);
        middle.Archives[0] = archived with { PackedCell = 123 };
        Assert.Same(archived, Assert.Single(step.CaptureSnapshot(backend).MaterialAuthority.Archives));
        ReplaceOwner(new(2, 20));
        ReplaceOwner(new(1, 9));
        ReplaceOwner(new(1, 12));
        var final = step.CaptureSnapshot(backend).MaterialAuthority;
        Assert.Equal([new(1, 9), A, new(1, 12), new(2, 20), B], final.KnownSlots);
        Assert.Equal([A, B], middle.KnownSlots);
        Assert.Equal([new(1, 9), A, new(2, 20), B], final.Archives.Select(a => a.Identity));
        Assert.Same(archived, final.Archives[1]);
        Assert.Equal(123u, Assert.Single(middle.Archives).PackedCell);
        Assert.Equal(new(1, 12), backend.Active);
    }

    [Fact]
    public void MovingOneOwnerOverAnotherArchivesOnlyTheDisplacedSlot()
    {
        var step = new FireSimStepCoordinator(2, 2, [A, B]);
        var backend = new Backend
        {
            Words = [
                0, 1, 11, 3, 0, 2, 21, 5, 0, 1,
                1, 2, 21, 5, 0, 0, 0, 0, 0, 1]
        };
        // Even when the destination is visited first the source is consumed
        // exactly once, and must not leave a second copy in the archive.
        var move = new FireSimMaterialHandoffBatch(1, [
            FireSimMaterialHandoffRequest.RestoreCaptured(0, A, B, 1),
            FireSimMaterialHandoffRequest.Remove(1, B, false)]);
        step.TryHandoffMaterial(backend, move, _ => { });
        Assert.True(step.OwnsSettledCell(0, B));
        Assert.False(step.OwnsSettledCell(1, B));
        Assert.False(step.TryGetMaterialArchive(B, out _));
        Assert.True(step.TryGetMaterialArchive(A, out var archive));
        Assert.Equal(3u, archive.PackedCell);
        backend.Active = B;
        var snapshot = step.CaptureSnapshot(backend);
        Assert.Equal(A, Assert.Single(snapshot.MaterialAuthority.Archives).Identity);

        var duplicate = new FireSimMaterialHandoffBatch(2, [
            FireSimMaterialHandoffRequest.Fresh(1, default, B, Material(9))]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, duplicate, _ => { }));
        Assert.Equal(1, backend.Uploads);
    }

    [Fact]
    public void UnownedWaterUpdatesPreserveActiveOwnersAndArchivesButAdvanceAttemptTokens()
    {
        var step = Coordinator();
        var backend = new Backend();
        step.TryHandoffMaterial(backend, Replace(), _ => { });
        backend.Active = B;
        var before = step.CaptureSnapshot(backend).MaterialAuthority;
        Assert.True(step.TryGetMaterialArchive(A, out var archive));

        var water = FireSimBaselineDefinition.Badwater;
        var batch = new FireSimMaterialHandoffBatch(2, [FireSimMaterialHandoffRequest.SetBaseline(1, default, water)]);
        backend.Words = [1, 0, 0, 0x4a0, 0, 0, 0, 0x4a0, water.CompanionMaterial, 1];
        Assert.NotNull(step.TryHandoffMaterial(backend, batch, r => Assert.True(r.Accepted)));
        var after = step.CaptureSnapshot(backend).MaterialAuthority;
        Assert.Equal(2u, after.LastAttemptToken);
        Assert.Equal(before.KnownSlots, after.KnownSlots);
        Assert.Equal(before.Archives, after.Archives);
        Assert.NotSame(before.KnownSlots, after.KnownSlots);
        Assert.True(step.TryGetMaterialArchive(A, out var same));
        Assert.Same(archive, same);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, batch, _ => { }));

        // An unowned expectation still has to agree with the actual active cell.
        var wrong = new FireSimMaterialHandoffBatch(3, [FireSimMaterialHandoffRequest.SetBaseline(0, default, water)]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, wrong, _ => { }));
        Assert.Equal(2, backend.Uploads);
    }

    [Fact]
    public void PreparationFailurePreservesFullQueueAndAuthorityButRequiresNewAttemptToken()
    {
        var step = Coordinator(1);
        var backend = new Backend { FailUpload = true };
        step.RegisterChange(new(0, AddWater: 1));
        var failure = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        Assert.Equal(FireSimStepInputOutcome.NotApplied, failure.Outcome);
        Assert.Equal(0u, step.CurrentTick);
        Assert.Equal(1, step.PendingChangeCount);
        Assert.True(step.IsSlotKnown(A));
        Assert.False(step.IsSlotKnown(B));
        backend.FailUpload = false;
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        Assert.NotNull(step.TryHandoffMaterial(backend, Replace(2), _ => { }));
        Assert.Equal((byte)1, backend.Changes[0].AddWater);
        Assert.Equal(2, backend.Changes.Length);
        Assert.Equal(0, step.PendingChangeCount);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void MaterialControlFollowsEveryOlderInputEvenWhenOrdinaryUploadBudgetIsFull(int pending)
    {
        var step = Coordinator(changeCapacity: 1);
        var backend = new Backend();
        var ordinary = Enumerable.Range(0, pending).Select(index => new FireSimChange(0, SetHeat: (byte)(index + 1))).ToArray();
        foreach (var change in ordinary) step.RegisterChange(change);
        int commits = 0;
        var result = step.TryHandoffMaterial(backend, Replace(), _ => commits++);
        Assert.NotNull(result); // A ghost owner cannot be simulated merely to drain this queue.
        Assert.Equal(ordinary, backend.Changes.Take(pending));
        Assert.Equal(pending + 1, backend.Changes.Length);
        Assert.NotNull(backend.Changes[^1].MaterialHandoff);
        Assert.Equal(0, step.PendingChangeCount);
        Assert.Equal(1u, step.CurrentTick);
        Assert.Equal(1, commits);
        Assert.Equal(1, backend.Uploads);
    }

    [Fact]
    public void FrozenControlBatchIgnoresInvalidCellsOnlyOnCommitAndLeavesNewCallbackInputsQueued()
    {
        var step = Coordinator(1);
        var backend = new Backend { FailUpload = true };
        step.RegisterChange(new(-1, SetFuel: 3));
        step.RegisterChange(new(0, AddWater: 1));
        step.RegisterChange(new(99, SetFuel: 3));
        step.RegisterChange(new(0, SetHeat: 2));
        Assert.Throws<FireSimStepInputException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        Assert.Equal(4, step.PendingChangeCount);
        backend.FailUpload = false;
        step.TryHandoffMaterial(backend, Replace(2), _ => step.RegisterChange(new(1, SetHeat: 4)));
        Assert.Equal(2, step.LastIgnoredChangeCount);
        Assert.Equal(3, backend.Changes.Length);
        Assert.Equal((byte)1, backend.Changes[0].AddWater);
        Assert.Equal((byte)2, backend.Changes[1].SetHeat);
        Assert.Equal(1, step.PendingChangeCount);
        step.Tick(backend);
        Assert.Equal(new FireSimChange(1, SetHeat: 4), Assert.Single(backend.Changes));
    }

    [Fact]
    public void MalformedInputCannotEnterOrConsumeAnOlderControlQueueOrAttempt()
    {
        var step = Coordinator(1);
        var backend = new Backend();
        step.RegisterChange(new(0, AddWater: 1));
        Assert.Throws<ArgumentException>(() => step.RegisterChange(new(0, CollectAsh: new(4))));
        Assert.Throws<ArgumentException>(() => step.RegisterChange(new(0, MaterialHandoff: Replace())));
        var stale = new FireSimMaterialHandoffBatch(1, [FireSimMaterialHandoffRequest.Remove(0, new(1, 12), false)]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, stale, _ => { }));
        Assert.Equal(0, backend.Uploads);
        Assert.Equal(1, step.PendingChangeCount);
        Assert.NotNull(step.TryHandoffMaterial(backend, Replace(1), _ => { }));
    }

    [Fact]
    public void WholeMaterialCapacityRejectsBeforeUpload()
    {
        var backend = new Backend { MaterialHandoffCapacity = 0 };
        Assert.Null(Coordinator().TryHandoffMaterial(backend, Replace(), _ => throw new Exception()));
        Assert.Equal(0, backend.Uploads);
    }

    [Fact]
    public void SnapshotsRefreshAfterRejectedAndAcceptedAttemptsWithoutPublishingCachedArrays()
    {
        var step = Coordinator();
        var backend = new Backend { Accepted = false };
        var original = step.CaptureSnapshot(backend);
        Assert.Equal(0u, original.MaterialAuthority.LastAttemptToken);
        original.MaterialAuthority.KnownSlots[0] = B;
        Assert.Equal(A, Assert.Single(step.CaptureSnapshot(backend).MaterialAuthority.KnownSlots));

        step.TryHandoffMaterial(backend, Replace(), _ => { });
        var rejected = step.CaptureSnapshot(backend).MaterialAuthority;
        Assert.Equal(1u, rejected.LastAttemptToken);
        Assert.Equal(A, Assert.Single(rejected.KnownSlots));
        Assert.Empty(rejected.Archives);

        backend.Accepted = true;
        step.TryHandoffMaterial(backend, Replace(2), _ => { });
        backend.Active = B;
        var accepted = step.CaptureSnapshot(backend).MaterialAuthority;
        Assert.Equal(2u, accepted.LastAttemptToken);
        Assert.Equal(new[] { A, B }, accepted.KnownSlots);
        var archive = Assert.Single(accepted.Archives);
        Assert.Equal(A, archive.Identity);
        accepted.Archives[0] = archive with { PackedCell = 0 };
        Assert.Equal(archive, Assert.Single(step.CaptureSnapshot(backend).MaterialAuthority.Archives));
    }

    [Fact]
    public void CoordinatorOwnsSingleUseArchiveAcrossActualAcceptedCommitCallbacks()
    {
        var step = Coordinator();
        var backend = new Backend();
        Assert.True(step.IsSlotKnown(A));
        Assert.False(step.IsSlotKnown(B));
        step.TryHandoffMaterial(backend, Replace(), receipt =>
        {
            Assert.True(receipt.Accepted);
            Assert.Throws<InvalidOperationException>(() => step.IsSlotKnown(B)); // Authority is still inside commit.
        });
        Assert.True(step.IsSlotKnown(A));
        Assert.True(step.IsSlotKnown(B));
        Assert.True(step.TryGetMaterialArchive(A, out var archive));
        Assert.Equal(3u, archive.PackedCell & 15u);
        var restore = new FireSimMaterialHandoffBatch(2, [FireSimMaterialHandoffRequest.RestoreArchived(0, B, archive)]);
        backend.Words = [0, 2, 21, Material(9).PackedMaterial, Material(9).CompanionMaterial,
                        1, 11, archive.PackedCell, archive.Companion, 1];
        step.TryHandoffMaterial(backend, restore, _ => { });
        Assert.False(step.TryGetMaterialArchive(A, out _));
        Assert.True(step.TryGetMaterialArchive(B, out _));
        var replay = new FireSimMaterialHandoffBatch(3, [FireSimMaterialHandoffRequest.RestoreArchived(1, default, archive)]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, replay, _ => { }));
        Assert.Equal(2, backend.Uploads);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, Replace(4), _ => { })); // Returning B cannot become fresh.
    }

    [Fact]
    public void RejectedMaterialReceiptStillCommitsEarlierOrdinaryInputsAndTickWithoutNewArchives()
    {
        var step = Coordinator();
        var backend = new Backend { Accepted = false };
        step.RegisterChange(new(0, AddWater: 1));
        var result = step.TryHandoffMaterial(backend, Replace(), receipt => Assert.False(receipt.Accepted));
        Assert.NotNull(result);
        Assert.Equal(1u, step.CurrentTick);
        Assert.Equal(0, step.PendingChangeCount);
        Assert.False(step.TryGetMaterialArchive(A, out _));
        Assert.Equal(2, backend.Changes.Length);
        Assert.Equal((byte)1, backend.Changes[0].AddWater);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        backend.Accepted = true;
        Assert.NotNull(step.TryHandoffMaterial(backend, Replace(2), _ => { }));
    }

    [Fact]
    public void RejectedReceiptWithDivergentActualOwnershipPoisonsAuthorityInsteadOfAdoptingIt()
    {
        var step = Coordinator();
        var backend = new Backend
        {
            Accepted = false,
            Words = [0, 1, 12, 0, 0, 1, 12, 0, 0, 2],
        };
        int callbacks = 0;
        var exception = Assert.Throws<FireSimStepInputException>(() =>
            step.TryHandoffMaterial(backend, Replace(), _ => callbacks++));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, exception.Outcome);
        Assert.Equal(0, callbacks);
        Assert.False(step.TryGetMaterialArchive(A, out _));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
        Assert.Throws<InvalidOperationException>(() => step.TryHandoffMaterial(backend, Replace(2), _ => { }));
    }

    [Fact]
    public void StaleHostOwnershipAndUnacknowledgedMarkerRejectBeforeRuntimeCall()
    {
        var step = Coordinator();
        var backend = new Backend();
        var wrongSlot = new FireSimMaterialHandoffBatch(1,
            [FireSimMaterialHandoffRequest.Remove(1, A, true)]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, wrongSlot, _ => { }));
        Assert.Equal(0, backend.Uploads);
        Assert.Throws<ArgumentException>(() => step.RegisterChange(new(0, MaterialHandoff: Replace())));
        Assert.Throws<ArgumentException>(() => step.TryTickWithInput(backend, new(0, MaterialHandoff: Replace()), () => { }));
    }

    [Fact]
    public void MissingOrMalformedReceiptMakesAuthorityIndeterminateAndBlocksFurtherTicks()
    {
        var step = Coordinator();
        var backend = new Backend { Words = [0] };
        var exception = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, exception.Outcome);
        Assert.False(step.TryGetMaterialArchive(A, out _));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
        Assert.Throws<InvalidOperationException>(() => step.TryHandoffMaterial(backend, Replace(2), _ => { }));
    }

    [Fact]
    public void UploadFailureIsNotAppliedAndCanRetryWithANewToken()
    {
        var step = Coordinator();
        var backend = new Backend { FailUpload = true };
        var exception = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        Assert.Equal(FireSimStepInputOutcome.NotApplied, exception.Outcome);
        Assert.Equal(0u, step.CurrentTick);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, Replace(), _ => { }));
        backend.FailUpload = false;
        Assert.NotNull(step.TryHandoffMaterial(backend, Replace(2), _ => { }));
    }

    [Fact]
    public void OriginatingTargetSurvivesListenerDeliveryAcrossOwnershipCommit()
    {
        var step = Coordinator();
        var backend = new Backend();
        var listener = new Listener();
        using var subscription = step.Subscribe(listener);
        step.TryHandoffMaterial(backend, Replace(), _ => { });
        Assert.Equal(new uint[] { 1, 2 }, listener.Deltas.Select(delta => delta.TargetId));
    }

    [Fact]
    public void HostCallbackFailureAfterAuthorityCommitIsIndeterminateAndCannotReplay()
    {
        var step = Coordinator();
        var backend = new Backend();
        var exception = Assert.Throws<FireSimStepInputException>(() => step.TryHandoffMaterial(backend, Replace(), receipt =>
        {
            Assert.True(step.TryGetMaterialArchive(A, out _));
            throw new InvalidOperationException("native publication failed");
        }));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, exception.Outcome);
        Assert.True(step.TryGetMaterialArchive(A, out var archive));
        Assert.Equal(3u, archive.PackedCell & 15u);
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
        Assert.Throws<InvalidOperationException>(() => step.TryHandoffMaterial(backend, Replace(2), _ => { }));
        Assert.Equal(1, backend.Uploads);
    }

    [Fact]
    public void ListenerFailureAfterHostCallbackIsCommittedAndAuthorityPublishesOnce()
    {
        var step = Coordinator();
        var backend = new Backend();
        using var subscription = step.Subscribe(new ThrowingListener());
        int callbacks = 0;
        var exception = Assert.Throws<FireSimStepInputException>(() =>
            step.TryHandoffMaterial(backend, Replace(), _ => callbacks++));
        Assert.Equal(FireSimStepInputOutcome.Committed, exception.Outcome);
        Assert.True(step.TryGetMaterialArchive(A, out var archive));
        Assert.Equal(1, callbacks);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, Replace(), _ => callbacks++));
        subscription.Dispose();
        step.Tick(backend); // Committed listener errors do not poison material authority.
        Assert.True(step.TryGetMaterialArchive(A, out var sameArchive));
        Assert.Same(archive, sameArchive);
        Assert.Equal(1, backend.Uploads);
    }

    private sealed class ThrowingListener : IFireSimListener
    {
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas) => throw new InvalidOperationException("listener failed");
    }

    private sealed class Listener : IFireSimListener
    {
        public CellDelta[] Deltas = [];
        public void OnFireSimDeltas(ReadOnlySpan<CellDelta> deltas) => Deltas = deltas.ToArray();
    }
    private sealed class Backend : IFireSimMaterialHandoffBackend, IFireSimAshCollectionBackend, IFireSimSnapshotBackend
    {
        public FireSimMaterialIdentity Active = A;
        public FireGrid SnapshotGrid => new(2, 1, 1);
        public FireSimParameters SnapshotParameters => FireSimParameters.Default;
        public uint SnapshotSeed => 1;
        public FireSimSnapshotBuffers ReadSnapshotBuffers() =>
            new([0, 0], [0, 0], [0, 0], [Active.TargetId, 0], [Active.SlotId, 0]);

        private FireSimMaterialHandoffBatch? batch;
        public int MaterialHandoffCapacity { get; set; } = 2;
        public int Uploads;
        public bool Accepted = true, FailUpload;
        public uint[]? Words;
        public FireSimChange[] Changes = [];
        public int ResourceReadIndex = -1;
        public bool MissingResourceReceipt;
        public FireSimAshApplicationOutcome ApplicationOutcome;
        public FireSimGpuChange ReadAppliedChange(int index)
        {
            ResourceReadIndex = index;
            var change = Changes[index];
            var encoded = FireSimGpuProtocol.EncodeChange(change);
            uint fields = encoded.AddFields | (MissingResourceReceipt ? 0u : 1u << 29);
            bool applied = !change.ApplyCleanAshLimit.HasValue || ApplicationOutcome == FireSimAshApplicationOutcome.Applied;
            if (applied) fields |= 1u << 27;
            if (change.ApplyCleanAshLimit.HasValue) fields |= (uint)ApplicationOutcome << 30;
            return new(encoded.CellIndex, encoded.SetMask, fields, change.WashOutAsh.HasValue ? 7u : encoded.SetValues);
        }
        public void PrepareMaterialHandoff(FireSimMaterialHandoffBatch value, int orderedCommandCount)
        {
            Uploads++;
            if (FailUpload) throw new InvalidOperationException("allocation failed");
            batch = value;
        }
        public uint[] ReadMaterialHandoffHeader() => [batch!.Token, Accepted ? 1u : 2u, (uint)batch.Requests.Count, Accepted ? uint.MaxValue : 0];
        public uint[] ReadMaterialHandoffReceipts(int count)
        {
            if (Words is not null) return Words;
            uint prior = Material(3).PackedMaterial;
            uint companion = Material(3).CompanionMaterial | 5u << 12;
            return Accepted
                ? [0, 1, 11, prior, companion, 2, 21, Material(9).PackedMaterial, Material(9).CompanionMaterial, 1]
                : [0, 1, 11, prior, companion, 1, 11, prior, companion, 3];
        }
        public void ResetDeltaCounter(uint tick) { }
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => Changes = changes;
        public void Simulate(uint tick) { }
        public CellDelta[] ReadDeltas(uint tick) => [new(0, 1, 2, 1), new(0, 3, 4, 2)];
        public void SwapBuffers(uint tick) { }
    }
}
