namespace Wildfire.Core;

public sealed partial class FireSimStepCoordinator
{
    // Never carry a partial queue, a paid input or an independent backend read.
    // Only ordinary ticks and standalone material transactions opt into this path.
    private ColdEdit? PlanColdEdit(IFireSimStepBackend backend, FireSimChangeQueue.Batch queued,
        FireSimMaterialHandoffBatch? handoff)
    {
        if (backend is not IFireSimColdEditBackend writer || _restPlan is not { } prior ||
            !ReferenceEquals(prior.Backend, writer) || queued.Changes.Length != _changes.Count) return null;
        if (handoff is not null && !FireSimRest.PreservesAsh(prior.Snapshot, handoff)) return null;
        var expected = queued.Changes.Length == 0 ? Array.Empty<CellDelta>() :
            FireSimRest.PredictWetness(prior.Snapshot, queued.Changes);
        return expected is null ? null : new(writer, prior.Snapshot, expected);
    }

    private sealed record ColdEdit(IFireSimColdEditBackend Backend, FireSimSnapshot Field, CellDelta[] Expected)
    {
        internal void AcceptWetness(CellDelta[] actual)
        {
            if (!actual.AsSpan().SequenceEqual(Expected))
                throw new InvalidOperationException("Wetness receipts differ from the planned changes.");
            foreach (var delta in actual) Field.Cells[delta.CellIndex] = delta.NewCell;
        }

        // DecodeReceipt already checked the material masks, transfer sources,
        // transaction status and identities. Its prior values must now match
        // the settled planes including any wetness edits earlier in this batch.
        internal void AcceptMaterial(FireSimMaterialHandoffReceipt receipt)
        {
            foreach (var cell in receipt.Cells)
            {
                int i = cell.CellIndex;
                if (Field.Cells[i] != cell.PriorCell || Field.CompanionFields[i] != cell.PriorCompanion ||
                    Field.TargetIds[i] != cell.Prior.TargetId || Field.SlotIds[i] != cell.Prior.SlotId)
                    throw new InvalidOperationException("Material receipt disagrees with the settled field.");
                ushort applied = checked((ushort)cell.AppliedCell);
                if (PackedCell.Heat(applied) != 0 || PackedCell.BurningLevel(applied) != 0)
                    throw new InvalidOperationException("Material transfer introduced heat or flames.");
                FireSimSnapshotValidation.ValidateCompanion(cell.AppliedCompanion);
                Field.Cells[i] = applied;
                Field.CompanionFields[i] = cell.AppliedCompanion;
                Field.TargetIds[i] = cell.Applied.TargetId;
                Field.SlotIds[i] = cell.Applied.SlotId;
            }
        }
    }

    private void CompleteColdEdit(ColdEdit edit, int materials)
    {
        edit.Backend.CompleteColdEdit(CurrentTick, edit.Expected.Length, materials);
        if (_changes.Count != 0) return;
        var snapshot = edit.Field with { Tick = CurrentTick, MaterialAuthority = _material.BorrowAuthority() };
        _restResult = new(edit.Backend, snapshot, new StationarySequence());
    }
}
