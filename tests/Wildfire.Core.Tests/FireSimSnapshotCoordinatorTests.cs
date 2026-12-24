namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    [Fact]
    public void RestoreTransfersValidatedUploadPlanesWithoutAliasingSaveOrMaterialAuthority()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2, out var planes);
        Assert.Equal(source.Cells, planes.Cells);
        Assert.Equal(source.TransportFields, planes.TransportFields);
        Assert.Equal(source.CompanionFields, planes.CompanionFields);
        Assert.Equal(source.TargetIds, planes.TargetIds);
        Assert.Equal(source.SlotIds, planes.SlotIds);
        planes.Cells[0] = 1;
        planes.TransportFields[0] = 1;
        planes.CompanionFields[0] = 1;
        planes.TargetIds[0] = 99;
        planes.SlotIds[0] = 999;
        Assert.True(step.OwnsSettledCell(0, new(2, 21)));
        Assert.True(step.TryGetMaterialArchive(new(1, 11), out _));
        FireSimSnapshotInspection.RequireUnchanged(FireSimSnapshotValidationTests.Valid(),
            step.CaptureSnapshot(new Backend(source)));
        source.SlotIds[0] = 0;
        Assert.Throws<ArgumentException>(() => new FireSimStepCoordinator(source, 2, out _));
    }

    [Fact]
    public void InitialOwnersAreSparseAndCannotShareASlot()
    {
        FireSimMaterialIdentity first = new(7, 8), second = new(7, 9);
        var step = new FireSimStepCoordinator(5, 5, [first, default, default, default, second]);
        Assert.True(step.OwnsSettledCell(4, second));
        Assert.False(step.OwnsSettledCell(1, first));
        Assert.Throws<ArgumentException>(() => new FireSimStepCoordinator(3, 3, [first, default, first]));
        Assert.Throws<ArgumentException>(() => new FireSimStepCoordinator(3, 3, [first, second]));
    }

    [Fact]
    public void CellInspectionRequiresTheActiveSlotOnASettledField()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        Assert.True(step.OwnsSettledCell(0, new(2, 21)));
        Assert.False(step.OwnsSettledCell(0, new(2, 22)));
        Assert.False(step.OwnsSettledCell(0, new(1, 11))); // archived
        Assert.False(step.OwnsSettledCell(1, new(2, 21)));
        Assert.False(step.OwnsSettledCell(1, default));
        var backend = new Backend(snapshot);
        backend.OnCapture = () => Assert.False(step.OwnsSettledCell(0, new(2, 21)));
        step.CaptureSnapshot(backend);
        Assert.True(step.OwnsSettledCell(0, new(2, 21)));
    }

    [Fact]
    public void InspectionsCheckEveryFieldAndBlockCaptureReentry()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot);
        var expected = step.CaptureSnapshot(backend);
        backend.OnCapture = () => Assert.Throws<InvalidOperationException>(() => step.RegisterChange(new(1, Ignite: true)));
        step.RequireUnchanged(backend, expected);
        Assert.Empty(step.CaptureHotTargets(backend, 5));
        snapshot.Cells[0] = PackedCell.SetHeat(0, 5);
        Assert.Throws<ArgumentException>(() => step.RequireUnchanged(backend, expected));
        var before = step.CaptureHotTargets(backend, 5);
        snapshot.Cells[0] = PackedCell.SetBurningLevel(0, 1);
        Assert.Equal(2u, Assert.Single(step.CaptureHotTargets(backend, 5)));
        snapshot.Cells[0] = 0;
        Assert.Equal(2u, Assert.Single(before));
        snapshot.TransportFields[0] = 1;
        Assert.Throws<ArgumentException>(() => step.RequireUnchanged(backend, expected));
        snapshot.TransportFields[0] = 0;
        snapshot.CompanionFields[0] = uint.MaxValue;
        Assert.Throws<ArgumentException>(() => step.CaptureHotTargets(backend, 5));
        snapshot.CompanionFields[0] = 0;
        step.RegisterChange(new(0, Ignite: true));
        Assert.Throws<ArgumentException>(() => step.RequireUnchanged(backend, expected));
        backend.Targets = [4, 0];
        Assert.Throws<InvalidOperationException>(() => step.CaptureHotTargets(backend, 5));
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
    }

    [Fact]
    public void PlanningBlocksWritesAndNestedReadsThroughTheLastCheckAndReleasesOnError()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        var scratch = new FireSimSnapshotWorkspace();
        uint tick = step.WithPlanningSnapshot(backend, scratch, snapshot =>
        {
            FireSimSnapshotInspection.RequireUnchanged(source, snapshot);
            Assert.True(step.IsSlotKnown(new(2, 21)));
            Assert.False(step.IsSlotKnown(new(2, 22)));
            Assert.True(step.TryGetMaterialArchive(new(1, 11), out _));
            Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
            Assert.Throws<InvalidOperationException>(() => step.RestoreTick(0));
            Assert.Throws<InvalidOperationException>(() => step.RegisterChange(new(0, Ignite: true)));
            Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
            Assert.Throws<InvalidOperationException>(() => step.CaptureForPlanning(backend, scratch));
            snapshot.Cells[0] ^= 1;
            Assert.NotEqual(source.Cells[0], snapshot.Cells[0]);
            return snapshot.Tick;
        });
        Assert.Equal(source.Tick, tick);
        Assert.Equal(1, backend.Captures);
        Assert.Throws<ApplicationException>(() => step.WithPlanningSnapshot<int>(backend, scratch,
            _ => throw new ApplicationException("settlement changed")));
        FireSimSnapshotInspection.RequireUnchanged(source, step.CaptureSnapshot(backend));
        step.Tick(backend);
    }

    [Fact]
    public void PlanningValidatesBeforeCallingThePlanner()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        source.TransportFields[0] = 0x10000;
        Assert.Throws<ArgumentException>(() => step.WithPlanningSnapshot<int>(backend, new(),
            _ => throw new ApplicationException("unexpected plan")));
        source.TransportFields[0] = 0;
        Assert.Equal(source.Tick, step.WithPlanningSnapshot(backend, new(), snapshot => snapshot.Tick));
    }

    [Fact]
    public void PlanningReusesGridStorageButNeverBorrowsGpuPlanesOrOverwritesSaves()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        var scratch = new FireSimSnapshotWorkspace();
        var saved = step.CaptureSnapshot(backend);
        var first = step.CaptureForPlanning(backend, scratch);
        source.Cells[1] = 7;
        source.CompanionFields[1] = 1;
        source.TransportFields[1] = 8;
        FireSimSnapshotInspection.RequireUnchanged(saved, first);
        Assert.Throws<ArgumentException>(() => step.RequireUnchanged(backend, first));

        first.TargetIds[0] = 77;
        first.SlotIds[0] = 88;
        first.MaterialAuthority.KnownSlots[0] = default;
        first.PendingChanges[0] = default;
        backend.OnCapture = () => Assert.Throws<InvalidOperationException>(() => step.CaptureForPlanning(backend, scratch));
        var next = step.CaptureForPlanning(backend, scratch);
        Assert.Same(first.Cells, next.Cells);
        Assert.Same(first.TransportFields, next.TransportFields);
        Assert.Same(first.CompanionFields, next.CompanionFields);
        Assert.Same(first.TargetIds, next.TargetIds);
        Assert.Same(first.SlotIds, next.SlotIds);
        FireSimSnapshotInspection.RequireUnchanged(source, next);
        FireSimSnapshotInspection.RequireUnchanged(FireSimSnapshotValidationTests.Valid(), saved);
        step.RequireUnchanged(backend, next);
    }

    [Fact]
    public void PlanningRejectsDamagedReadsAndRefreshesAllPlanesAfterRetryOrResize()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        var scratch = new FireSimSnapshotWorkspace();
        step.CaptureForPlanning(backend, scratch);
        source.TransportFields[0] = 0x10000;
        Assert.Throws<ArgumentException>(() => step.CaptureForPlanning(backend, scratch));
        source.TransportFields[0] = 9;
        FireSimSnapshotInspection.RequireUnchanged(source, step.CaptureForPlanning(backend, scratch));

        const int n = 128 * 128 * 33;
        var large = source with
        {
            Grid = new(128, 128, 33), Cells = new ushort[n], CompanionFields = new uint[n],
            TargetIds = new uint[n], SlotIds = new uint[n], TransportFields = new uint[n]
        };
        large.TargetIds[^1] = 2;
        large.SlotIds[^1] = 21;
        backend = new Backend(large);
        step = new FireSimStepCoordinator(large, 2);
        FireSimSnapshotInspection.RequireUnchanged(large, step.CaptureForPlanning(backend, scratch));
        long start = GC.GetAllocatedBytesForCurrentThread();
        var plan = step.CaptureForPlanning(backend, scratch);
        long planned = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        var save = step.CaptureSnapshot(backend);
        long saved = GC.GetAllocatedBytesForCurrentThread() - start;
        FireSimSnapshotInspection.RequireUnchanged(save, plan);
        Assert.True(saved - planned >= 18L * n - 16384, $"save={saved}, planning={planned}");
        backend.Targets[^1] = 0;
        Assert.Throws<InvalidOperationException>(() => step.CaptureForPlanning(backend, scratch));
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
    }

    [Fact]
    public void TwoReadOnlyInspectionsAvoidTwoGridCopies()
    {
        const int n = 165000;
        var snapshot = FireSimSnapshotValidationTests.Valid() with
        {
            Grid = new(100, 50, 33), Cells = new ushort[n], CompanionFields = new uint[n],
            TargetIds = new uint[n], SlotIds = new uint[n], TransportFields = new uint[n]
        };
        snapshot.TargetIds[0] = 2;
        snapshot.SlotIds[0] = 21;
        var step = new FireSimStepCoordinator(snapshot, n);
        var backend = new Backend(snapshot);
        var expected = step.CaptureSnapshot(backend);
        void Inspect()
        {
            step.RequireUnchanged(backend, expected);
            step.CaptureHotTargets(backend, 5);
        }
        Inspect();
        long start = GC.GetAllocatedBytesForCurrentThread();
        Inspect();
        long inspected = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        step.CaptureSnapshot(backend);
        step.CaptureSnapshot(backend);
        long copied = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.True(copied - inspected >= n * 36L - 16384, $"copies={copied}, inspections={inspected}");
    }

    [Fact]
    public void CoordinatorTransfersAnIndependentValidatedCopyOfBorrowedGpuBuffers()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot);
        var first = step.CaptureValidatedSnapshot(backend);
        var second = step.CaptureValidatedSnapshot(backend);
        snapshot.Cells[0] = 15;
        var a = first.Take(); var b = second.Take();
        Assert.Equal((ushort)0, a.Cells[0]); Assert.Equal((ushort)0, b.Cells[0]);
        a.Cells[0] = 8;
        Assert.Equal((ushort)0, b.Cells[0]);
        Assert.Equal(snapshot.MaterialAuthority.Archives, b.MaterialAuthority.Archives);
        Assert.Throws<InvalidOperationException>(first.Take);
        backend.Targets = [9, 0];
        Assert.Throws<InvalidOperationException>(() => step.CaptureValidatedSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
    }

    [Fact]
    public void RestorePreservesArchiveAuthorityAttemptTokenAndPendingOrder()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot);
        var capture = step.CaptureSnapshot(backend);
        Assert.Equal(4u, capture.Tick);
        Assert.Equal(snapshot.PendingChanges, capture.PendingChanges);
        Assert.True(step.TryGetMaterialArchive(new(1, 11), out var archive));
        Assert.Equal(0u, archive.PackedCell);
        Assert.True(step.IsSlotKnown(new(1, 11))); // Archived, exhausted identity remains known after restore.
        Assert.True(step.IsSlotKnown(new(2, 21)));
        Assert.False(step.IsSlotKnown(new(2, 22)));
        var stale = new FireSimMaterialHandoffBatch(1, [FireSimMaterialHandoffRequest.RestoreArchived(0, new(2, 21), archive)]);
        Assert.Throws<ArgumentException>(() => step.TryHandoffMaterial(backend, stale, _ => { }));
        step.Tick(backend);
        Assert.Equal(snapshot.PendingChanges, backend.Applied);
    }

    [Fact]
    public void CaptureBlocksReentrantStepsQueuedInputAndTickMutationWithoutChangingState()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot);
        backend.OnCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
            Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
            Assert.Throws<InvalidOperationException>(() => step.RegisterChange(new(0, AddWater: 3)));
            Assert.Throws<InvalidOperationException>(() => step.RestoreTick(99));
            Assert.Throws<InvalidOperationException>(() => step.IsSlotKnown(new(2, 22)));
        };
        var capture = step.CaptureSnapshot(backend);
        Assert.Equal(snapshot.PendingChanges, capture.PendingChanges);
        Assert.Equal(4u, capture.Tick);
    }

    [Theory]
    [InlineData("simulate")]
    [InlineData("read")]
    [InlineData("swap")]
    public void ZeroInputUnknownGpuFailureBlocksSnapshotAndFurtherTicks(string stage)
    {
        var snapshot = FireSimSnapshotValidationTests.Valid() with { PendingChanges = [] };
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot) { FailingStage = stage };
        var failure = Assert.Throws<FireSimStepInputException>(() => step.Tick(backend));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
        backend.FailingStage = null;
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
        Assert.Equal(0, backend.Captures);
        Assert.Throws<InvalidOperationException>(() => step.IsSlotKnown(new(2, 22)));
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]     // missing
    [InlineData(0, 0, 2, 21)]    // moved
    [InlineData(2, 21, 1, 11)]   // extra
    [InlineData(2, 21, 0, 11)]   // orphan slot
    [InlineData(2, 21, 1, 0)]    // orphan target
    public void ReadbackRejectsMissingOrUnexpectedSparseOwners(uint target, uint slot, uint extraTarget, uint extraSlot)
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot with { TargetIds = [target, extraTarget], SlotIds = [slot, extraSlot] });
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void ReadOnlyCaptureFailureCanRetryButConfirmedOwnershipDivergenceCannot()
    {
        var snapshot = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(snapshot, 2);
        var backend = new Backend(snapshot) { FailingStage = "capture" };
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
        backend.FailingStage = null;
        Assert.Equal(snapshot.Cells, step.CaptureSnapshot(backend).Cells);
        backend.Targets = [9, 0];
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void LegacyInitializationIsOnceOnlyAndFailedPartialUploadCannotClearUncertainty()
    {
        var step = new FireSimStepCoordinator(2, 2);
        var empty = FireSimSnapshotValidationTests.Valid() with
        {
            TargetIds = [0, 0], SlotIds = [0, 0], PendingChanges = [], MaterialAuthority = new(0, [], []),
        };
        var backend = new Backend(empty);
        step.InitializeLegacyBuffers(0, () => { });
        Assert.Throws<InvalidOperationException>(() => step.InitializeLegacyBuffers(0, () => { }));
        Assert.Equal(FireSimSnapshotCapability.LegacyMaterialHistoryUnavailable, step.SnapshotCapability);
        Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => step.CaptureForPlanning(backend, new()));
        Assert.NotNull(step.CaptureLegacySnapshot(backend));
        Assert.Equal(empty.TransportFields[0], step.InspectTransportCell(backend, 0));
        Assert.Throws<InvalidOperationException>(() => step.IsSlotKnown(new(2, 22)));
        var failed = new FireSimStepCoordinator(2, 2);
        Assert.Throws<InvalidOperationException>(() => failed.InitializeLegacyBuffers(4, () => throw new InvalidOperationException("upload failed")));
        Assert.Throws<InvalidOperationException>(() => failed.InitializeLegacyBuffers(4, () => { }));
        Assert.Throws<InvalidOperationException>(() => failed.CaptureSnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => failed.CaptureLegacySnapshot(backend));
        Assert.Throws<InvalidOperationException>(() => failed.InspectTransportCell(backend, 0));
        Assert.Throws<InvalidOperationException>(() => failed.Tick(backend));
    }

    private class Backend(FireSimSnapshot snapshot) : IFireSimRestBackend, IFireSimMaterialHandoffBackend
    {
        public string? FailingStage;
        public Action? OnCapture;
        public int Captures;
        public List<uint> Rested { get; } = [];
        public void CompleteRest(uint tick) { Fail("rest"); Rested.Add(tick); }
        public uint[] Targets = snapshot.TargetIds;
        public FireSimChange[] Applied = [];
        public FireGrid SnapshotGrid => snapshot.Grid;
        public FireSimParameters SnapshotParameters => snapshot.Parameters;
        public uint SnapshotSeed => snapshot.Seed;
        public FireSimSnapshotBuffers ReadSnapshotBuffers()
        {
            Captures++; OnCapture?.Invoke(); Fail("capture");
            return new(snapshot.Cells, snapshot.TransportFields, snapshot.CompanionFields, Targets, snapshot.SlotIds);
        }
        public void ResetDeltaCounter(uint tick) => Fail("reset");
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) { Fail("apply"); Applied = changes; }
        public void Simulate(uint tick) => Fail("simulate");
        public CellDelta[] Deltas = [];
        public CellDelta[] ReadDeltas(uint tick) { Fail("read"); return Deltas; }
        public void SwapBuffers(uint tick) => Fail("swap");
        private void Fail(string stage) { if (stage == FailingStage) throw new InvalidOperationException(stage); }
        public int MaterialHandoffCapacity => 2;
        public void PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int orderedCommandCount) => throw new NotSupportedException();
        public uint[] ReadMaterialHandoffHeader() => throw new NotSupportedException();
        public uint[] ReadMaterialHandoffReceipts(int count) => throw new NotSupportedException();
    }
}
