namespace Wildfire.Core;

/// <summary>
/// Caller-owned scratch storage for synchronous planning. A capture overwrites the five
/// grid arrays returned on the previous call, even if validation fails. Never use this
/// storage for a published snapshot, or share it across concurrent operations.
/// </summary>
public sealed class FireSimSnapshotWorkspace
{
    private FireSimSnapshotBuffers? _planes;

    internal FireSimSnapshot CopyFrom(FireSimSnapshot source)
    {
        var copy = FireSimSnapshotValidation.CopyForPlanning(source, _planes);
        if (_planes?.Cells != copy.Cells)
            _planes = new(copy.Cells, copy.TransportFields, copy.CompanionFields, copy.TargetIds, copy.SlotIds);
        return copy;
    }
}
