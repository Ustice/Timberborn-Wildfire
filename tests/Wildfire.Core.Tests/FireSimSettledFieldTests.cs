namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class DirectBackend(FireSimSnapshot source) : Backend(source), IFireSimSnapshotWriter
    {
        internal readonly List<ushort[]> Writes = [];
        internal bool FailAfterCells;

        public void ReadInto(FireSimSnapshotBuffers destination)
        {
            var current = ReadSnapshotBuffers();
            Writes.Add(destination.Cells);
            current.Cells.CopyTo(destination.Cells, 0);
            if (FailAfterCells) throw new IOException("interrupted read");
            current.CompanionFields.CopyTo(destination.CompanionFields, 0);
            current.TransportFields.CopyTo(destination.TransportFields, 0);
            current.TargetIds.CopyTo(destination.TargetIds, 0);
            current.SlotIds.CopyTo(destination.SlotIds, 0);
        }
    }

    [Fact]
    public void SettledCellsAndAirStayUnchangedAcrossReaders()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new DirectBackend(source);
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var cells, out var air));
        if (cells is System.Collections.ICollection { SyncRoot: ushort[] heat }) heat[0] ^= 1;
        if (air is System.Collections.ICollection { SyncRoot: uint[] smoke }) smoke[0] ^= 1;
        Assert.True(step.TryObserveSettledField(backend, out var again, out var transport));
        Assert.Equal((source.Cells[0], source.TransportFields[0]), (again[0], transport[0]));
    }

    [Fact]
    public void TransportInspectionReadsFreshIntoScratchAndKeepsTheSaveIndependent()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new DirectBackend(source);
        var saved = step.CaptureSnapshot(backend);
        step.StageSettledField(backend, 5);
        source.TransportFields[1] = 0x1234;
        backend.OnCapture = () =>
            Assert.Throws<InvalidOperationException>(() => step.InspectTransportCell(backend, 0));

        Assert.Equal(0x1234u, step.InspectTransportCell(backend, 1));
        Assert.Equal(3, backend.Writes.Count);
        Assert.Same(backend.Writes[1], backend.Writes[2]);
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        FireSimSnapshotInspection.RequireUnchanged(FireSimSnapshotValidationTests.Valid(), saved);
        backend.OnCapture = null;
        Assert.Equal(source.PendingChanges, step.CaptureSnapshot(backend).PendingChanges);
    }

    [Fact]
    public void TransportInspectionStillRejectsPartialReadsAndUnrelatedCorruption()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new DirectBackend(source) { FailAfterCells = true };
        Assert.Throws<ArgumentOutOfRangeException>(() => step.InspectTransportCell(backend, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => step.InspectTransportCell(backend, 2));
        Assert.Empty(backend.Writes);
        Assert.Throws<IOException>(() => step.InspectTransportCell(backend, 0));
        backend.FailAfterCells = false;
        source.CompanionFields[1] = uint.MaxValue;
        Assert.Throws<ArgumentException>(() => step.InspectTransportCell(backend, 0));
        source.CompanionFields[1] = 0;
        Assert.Equal(0u, step.InspectTransportCell(backend, 0));
        backend.Targets[1] = 9;
        Assert.Throws<InvalidOperationException>(() => step.InspectTransportCell(backend, 0));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }

    [Fact]
    public void DirectReadReusesAllPlanesWithoutOverwritingTheSaveOrItsIndependentComparison()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new DirectBackend(source);
        var saved = step.CaptureSnapshot(backend);
        step.StageSettledField(backend, 5);
        var plan = step.PlanSettledField(backend, current => current);
        Assert.Equal(2, backend.Writes.Count);
        Assert.Same(backend.Writes[0], backend.Writes[1]);
        Assert.Same(backend.Writes[1], plan.Cells);
        Assert.NotSame(plan.Cells, saved.Cells);
        FireSimSnapshotInspection.RequireUnchanged(saved, plan);
        source.Cells[1] ^= 1;
        Assert.Throws<ArgumentException>(() => step.RequireUnchanged(backend, plan));
        FireSimSnapshotInspection.RequireUnchanged(saved, plan);
        step.StageSettledField(backend, 5);
        FireSimSnapshotInspection.RequireUnchanged(FireSimSnapshotValidationTests.Valid(), saved);
        step.PlanSettledField(backend, current =>
        {
            FireSimSnapshotInspection.RequireUnchanged(source, current);
            Assert.Same(plan.TransportFields, current.TransportFields);
            Assert.Same(plan.CompanionFields, current.CompanionFields);
            Assert.Same(plan.TargetIds, current.TargetIds);
            Assert.Same(plan.SlotIds, current.SlotIds);
            return true;
        });
    }

    [Fact]
    public void PartialOrInvalidDirectReadsCannotPublishAStaleOrMixedField()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new DirectBackend(source);
        step.StageSettledField(backend, 5);
        backend.FailAfterCells = true;
        source.Cells[1] ^= 1;
        Assert.Throws<IOException>(() => step.StageSettledField(backend, 5));
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        backend.FailAfterCells = false;
        source.TransportFields[0] = 0x10000;
        Assert.Throws<ArgumentException>(() => step.StageSettledField(backend, 5));
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        source.TransportFields[0] = 6;
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var cells, out var air));
        Assert.Equal(source.Cells, cells);
        Assert.Equal(source.TransportFields, air);
        backend.Targets[0] ^= 1;
        Assert.Throws<InvalidOperationException>(() => step.StageSettledField(backend, 5));
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
    }

    [Fact]
    public void FrameChecksAreValidOnlyForOneExactSettledReadEvenAtTheSameTick()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        Assert.Null(step.PeekSettledMaterial(backend, out _, out _, out _));
        step.StageSettledField(backend, 5);
        var first = step.PeekSettledMaterial(backend, out var cells, out var materials, out var targets);
        Assert.NotNull(first);
        Assert.True(cells.SequenceEqual(source.Cells));
        Assert.True(materials.SequenceEqual(source.CompanionFields));
        Assert.True(targets.SequenceEqual(source.TargetIds));
        Assert.Same(first, step.PeekSettledMaterial(backend, out _, out _, out _));
        step.InvalidateSettledField();
        Assert.Null(step.PeekSettledMaterial(backend, out _, out _, out _));
        step.StageSettledField(backend, 5);
        var second = step.PeekSettledMaterial(backend, out _, out _, out _);
        Assert.NotNull(second);
        step.PlanSettledField(backend, snapshot =>
        {
            Assert.False(first.Matches(snapshot));
            Assert.True(second.Matches(snapshot));
            Assert.False(second.Matches(snapshot with { }));
            Assert.Null(step.PeekSettledMaterial(backend, out _, out _, out _));
            return true;
        });
        Assert.Null(step.PeekSettledMaterial(backend, out _, out _, out _));
    }

    [Fact]
    public void ClosureObserversAndNextPlanShareOneValidatedReadWithoutExposingMutablePlanes()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        source.Cells[0] = PackedCell.SetHeat(0, 5);
        source.TransportFields[0] = 7;
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);

        Assert.Equal(2u, Assert.Single(step.StageSettledField(backend, 5)));
        Assert.True(step.SettledTransport(backend, source.Tick + 1).IsEmpty);
        Assert.True(step.TryObserveSettledField(backend, out var cells, out var transport));
        Assert.Throws<NotSupportedException>(() => ((IList<ushort>)cells)[0] = 0);
        Assert.Throws<NotSupportedException>(() => ((IList<uint>)transport)[0] = 12);
        Assert.Equal(7u, step.SettledTransport(backend, source.Tick)[0]);
        Assert.Equal(source.Tick, step.PlanSettledField(backend, snapshot =>
        {
            FireSimSnapshotInspection.RequireUnchanged(source, snapshot);
            Assert.Throws<InvalidOperationException>(() => step.InvalidateSettledField());
            Assert.Throws<InvalidOperationException>(() => step.StageSettledField(backend, 5));
            Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
            Assert.Throws<InvalidOperationException>(() => step.RegisterChange(new(0, Ignite: true)));
            Assert.Throws<InvalidOperationException>(() => step.CaptureSnapshot(backend));
            Assert.True(step.IsSlotKnown(new(2, 21)));
            return snapshot.Tick;
        }));
        Assert.Equal(1, backend.Captures);
        Assert.True(step.SettledTransport(backend, source.Tick).IsEmpty);
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        source.TransportFields[0] = 33;
        Assert.Equal(33u, step.PlanSettledField(backend, s => s.TransportFields[0]));
        Assert.Equal(2, backend.Captures);
        Assert.Equal(7u, transport[0]);
    }

    [Fact]
    public void SparseClosureFollowsLiveHeatAndRejectsCorruptionWithUnchangedAuthority()
    {
        var source = FireSimSnapshotValidationTests.Valid() with
        {
            Grid = new(5, 1, 1), TargetIds = [2, 2, 0, 3, 4], SlotIds = [21, 22, 0, 31, 41],
            MaterialAuthority = new(0, [new(2, 21), new(2, 22), new(3, 31), new(4, 41)], []),
            Cells = [PackedCell.SetHeat(0, 5), ushort.MaxValue, ushort.MaxValue, 0, PackedCell.SetBurningLevel(0, 1)],
            CompanionFields = new uint[5], TransportFields = new uint[5]
        };
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        Assert.True(step.StageSettledField(backend, 5).SetEquals([2u, 4u]));
        source.Cells[0] = source.Cells[1] = 0;
        source.Cells[3] = PackedCell.SetHeat(0, 6);
        Assert.True(step.StageSettledField(backend, 5).SetEquals([3u, 4u]));
        Assert.True(step.StageSettledField(backend, 0).SetEquals([2u, 3u, 4u]));

        source.CompanionFields[^1] = 0x80000000;
        Assert.Throws<ArgumentException>(() => step.StageSettledField(backend, 5));
        Assert.False(step.TryObserveSettledField(backend, out _, out _));
        source.CompanionFields[^1] = 0;
        Assert.True(step.StageSettledField(backend, 5).SetEquals([3u, 4u]));
        (source.SlotIds[0], source.SlotIds[1]) = (source.SlotIds[1], source.SlotIds[0]);
        Assert.Throws<InvalidOperationException>(() => step.StageSettledField(backend, 5));
    }

    [Fact]
    public void UnchangedPlanesShareImmutableViewsAndLateChangesNeverOverwriteAnOlderObservation()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var a, out var b));
        var originalCell = a[^1];
        var originalTransport = b[^1];
        source.Cells[^1] ^= 1;
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var c, out var d));
        Assert.NotSame(a, c);
        Assert.Same(b, d);
        Assert.Equal(originalCell, a[^1]);
        Assert.Equal(source.Cells[^1], c[^1]);
        source.TransportFields[^1] ^= 1;
        step.StageSettledField(backend, 5);
        Assert.True(step.TryObserveSettledField(backend, out var e, out var f));
        Assert.Same(c, e);
        Assert.NotSame(d, f);
        Assert.Equal(originalTransport, b[^1]);
        Assert.Equal(source.TransportFields[^1], f[^1]);
    }

    [Fact]
    public void QueuedChangesStepsAndParameterChangesInvalidateBeforePlanningEvenAtTheSameTick()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 3);
        var backend = new Backend(source);
        step.StageSettledField(backend, 5);
        step.RegisterChange(new(0, AddWater: 3));
        Assert.Equal(source.PendingChanges.Length + 1, step.PlanSettledField(backend, s => s.PendingChanges.Length));
        Assert.Equal(2, backend.Captures);
        step.StageSettledField(backend, 5);
        step.Tick(backend);
        step.RestoreTick(source.Tick);
        source.TransportFields[0] = 2;
        Assert.Equal(2u, step.PlanSettledField(backend, s => s.TransportFields[0]));
        Assert.Equal(4, backend.Captures);
        step.StageSettledField(backend, 5);
        step.InvalidateSettledField();
        source.Cells[0] = 99;
        Assert.Equal(99, step.PlanSettledField(backend, s => s.Cells[0]));
        Assert.Equal(6, backend.Captures);
    }

    [Fact]
    public void NeverReuseAfterBackendSwitchReadFailureOrRejectedPlanAndAlwaysReadSavesDirectly()
    {
        var source = FireSimSnapshotValidationTests.Valid();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new Backend(source);
        var other = new Backend(source);
        step.StageSettledField(backend, 5);
        var saved = step.CaptureSnapshot(backend);
        Assert.Equal(2, backend.Captures);
        Assert.True(step.SettledTransport(backend, source.Tick).IsEmpty);
        step.StageSettledField(backend, 5);
        Assert.True(step.SettledTransport(other, source.Tick).IsEmpty);
        Assert.False(step.TryObserveSettledField(other, out _, out _));
        step.PlanSettledField(other, s => s.Tick);
        Assert.Equal(1, other.Captures);
        step.StageSettledField(backend, 5);
        Assert.Throws<ApplicationException>(() => step.PlanSettledField<int>(backend, _ => throw new ApplicationException()));
        Assert.True(step.SettledTransport(backend, source.Tick).IsEmpty);
        step.StageSettledField(backend, 5);
        source.TransportFields[0] = uint.MaxValue;
        Assert.Throws<ArgumentException>(() => step.CaptureSnapshot(backend));
        Assert.True(step.SettledTransport(backend, source.Tick).IsEmpty);
        Assert.Throws<ArgumentException>(() => step.StageSettledField(backend, 5));
        Assert.True(step.SettledTransport(backend, source.Tick).IsEmpty);
        Assert.Throws<ArgumentException>(() => step.PlanSettledField(backend, s => s.Tick));
        FireSimSnapshotInspection.RequireUnchanged(FireSimSnapshotValidationTests.Valid(), saved);
    }
}
