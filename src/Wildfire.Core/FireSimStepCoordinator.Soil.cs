namespace Wildfire.Core;

public readonly record struct FireSimSoilChange(int CellIndex, byte Grade);

/// <summary>Upload the specified companion words in place, without swapping buffers.</summary>
public interface IFireSimSoilWriter : IFireSimSnapshotBackend
{
    void UploadSoil(uint[] companions, int start, int count);
}

public sealed partial class FireSimStepCoordinator
{
    // Called after native validation and before the first queued input. Soil belongs
    // to a location, so even a same-step material transfer must inherit this grade.
    public void RefreshSoil(IFireSimSoilWriter backend, IReadOnlyList<FireSimSoilChange> edits)
    {
        ValidateBackend(backend);
        if (edits.Count == 0) return;
        var rest = _restPlan;
        var active = _activePlan;
        if (rest is not null && !ReferenceEquals(rest.Backend, backend) ||
            active is not null && !ReferenceEquals(active.Backend, backend))
            throw new InvalidOperationException("Soil changes require the planned backend.");
        var field = rest?.Snapshot ?? active?.Snapshot ?? CaptureForPlanning(backend, _settledWorkspace);
        int previous = -1;
        foreach (var edit in edits)
        {
            if (edit.CellIndex <= previous || edit.CellIndex >= _cellCount || edit.Grade > 7)
                throw new ArgumentException("Expected ordered, distinct soil grades in this grid.", nameof(edits));
            previous = edit.CellIndex;
        }

        InvalidateSettledField();
        _snapshotPhase = SnapshotPhase.Reading;
        try
        {
            foreach (var edit in edits)
            {
                ref uint word = ref field.CompanionFields[edit.CellIndex];
                word = (word & ~(7u << 25)) | ((uint)edit.Grade << 25);
            }
            // The staged range is contiguous and bounded by one slice. Upload it
            // once rather than crossing the graphics API for each affected root.
            int start = edits[0].CellIndex;
            backend.UploadSoil(field.CompanionFields, start, previous - start + 1);
            // Soil alone cannot ignite a cold field or move ash. Retain the
            // transport proof, but expire any proof of identical material planes.
            if (rest is not null) _restPlan = rest with { Sequence = rest.Sequence.AfterColdEdit(null) };
            _activePlan = active;
        }
        catch
        {
            _stateUncertain = true;
            throw;
        }
        finally { _snapshotPhase = SnapshotPhase.Idle; }
    }
}
