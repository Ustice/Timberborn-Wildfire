namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Never carry a partial queue, a paid input or an independent backend read.
    // Only ordinary ticks and standalone material transactions opt into this path.
    private ColdEdit? PlanColdEdit(IFireSimStepBackend backend, FireSimChangeQueue.Batch queued,
        FireSimMaterialHandoffBatch? handoff)
    {
        if (HasExhaust || backend is not IFireSimColdEditBackend writer || _restPlan is not { } prior ||
            !ReferenceEquals(prior.Backend, writer) || queued.Changes.Length != _changes.Count) return null;
        if (handoff is not null && !FireSimRest.PreservesAsh(prior.Snapshot, handoff)) return null;
        var expected = queued.Changes.Length == 0 ? Array.Empty<CellDelta>() :
            FireSimRest.PredictWetness(prior.Snapshot, queued.Changes);
        return expected is null ? null : new(writer, prior, expected);
    }

    private sealed record ColdEdit(IFireSimColdEditBackend Backend, RestingField Prior, CellDelta[] Expected)
    {
        internal FireSimSnapshot Field => Prior.Snapshot;

        // Called only for an ordinary tick. A handoff must see the wetness
        // commands in the same shader dispatch as the ownership transfer.
        internal Action? PrepareWetnessUpload() =>
            Backend is IFireSimWetnessWriter writer && Expected.Length <= writer.WetnessUploadLimit
                ? () => writer.UploadWetness(Expected)
                : null;

        internal void AcceptWetness(CellDelta[] actual)
        {
            if (!actual.AsSpan().SequenceEqual(Expected))
                throw new InvalidOperationException("Wetness receipts differ from the planned changes.");
            foreach (var delta in actual) Field.Cells[delta.CellIndex] = delta.NewCell;
        }
    }

    private void CompleteColdEdit(ColdEdit edit, IReadOnlyList<FireSimMaterialCellReceipt> materials,
        FireSimMaterialHandoffBatch? accepted = null)
    {
        edit.Backend.CompleteColdEdit(CurrentTick, edit.Expected.Length, materials.Count);
        if (_changes.Count != 0) return;
        // These receipts name every possible write since the prior rest.
        // Observers can skip ticks, so accumulate pages until the next read.
        if (_observedCells is PublishedPages<ushort> && edit.Prior.Sequence.SharesTransportWith(_observedSequence))
        {
            foreach (var delta in edit.Expected) _editedPages.Add(PublishedPages<ushort>.PageIndex(delta.CellIndex));
            foreach (var cell in materials) _editedPages.Add(PublishedPages<ushort>.PageIndex(cell.CellIndex));
        }
        var snapshot = edit.Field with { Tick = CurrentTick, MaterialAuthority = _material.BorrowAuthority() };
        _restResult = edit.Prior with
        {
            Snapshot = snapshot,
            Sequence = edit.Prior.Sequence.AfterColdEdit(accepted),
            BaselineIdentity = accepted is null ? edit.Prior.BaselineIdentity : null
        };
    }
}
