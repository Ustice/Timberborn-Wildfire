namespace Wildfire.Core;

/// <summary>
/// Caller-owned scratch storage for synchronous planning. A capture overwrites the five
/// grid arrays returned on the previous call, even if validation fails. Never use this
/// storage for a published snapshot, or share it across concurrent operations.
/// </summary>
public sealed class FireSimSnapshotWorkspace
{
    private FireSimSnapshotBuffers? _planes;

    // Only ReadSnapshot supplies this source. It has already matched every
    // target and slot against the coordinator. An ownership edit replaces the
    // private authority object, even when the number of owners stays the same.
    // Never key this on the mutable copy handed out to the planner.
    private FireSimMaterialAuthoritySnapshot? _checkedAuthority;

    internal FireSimSnapshotBuffers Read(IFireSimSnapshotBackend backend, int count)
    {
        if (backend is not IFireSimSnapshotWriter writer) return backend.ReadSnapshotBuffers();
        if (_planes is null || _planes.Cells.Length != count)
            _planes = FireSimSnapshotBuffers.Allocate(count);
        writer.ReadInto(_planes);
        return _planes;
    }

    internal FireSimSnapshot CopyFromMatchedBackend(FireSimSnapshot source)
    {
        var copy = FireSimSnapshotValidation.CopyForPlanning(source, _planes, _checkedAuthority);
        _checkedAuthority = source.MaterialAuthority;
        if (_planes?.Cells != copy.Cells)
            _planes = new(copy.Cells, copy.TransportFields, copy.CompanionFields, copy.TargetIds, copy.SlotIds);
        return copy;
    }
}
