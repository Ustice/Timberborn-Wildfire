namespace Wildfire.Core;

/// <summary>Opt in only when simulation emits every fire or atmospheric
/// change with its prior value and never edits material or identity planes.
/// ReportsInputs additionally guarantees ordered edits with a marker at
/// each material transfer, followed by the simulation changes.</summary>
public interface IFireSimFieldDeltaBackend : IFireSimSnapshotBackend
{
    bool ReportsTransport { get; }
    bool ReportsInputs { get; }
    CellDelta[] ReadDeltas(uint tick, ref FireSimFieldPatch patch);
}

/// <summary>Synchronous access to one previously validated planning field.
/// A backend can report changes but cannot retain the field or edit ownership.</summary>
public ref struct FireSimFieldPatch
{
    private readonly FireSimSnapshot? _before;
    private readonly HashSet<int>? _editedPages;
    private FireSimMaterialHandoffReceipt? _pending;

    internal FireSimFieldPatch(FireSimSnapshot before, FireSimMaterialHandoffReceipt? pending,
        HashSet<int>? editedPages)
    {
        _before = before;
        _editedPages = editedPages;
        _pending = pending;
        StaticMaterialChanged = pending is not null;
    }

    public void Transfer(uint token)
    {
        if (_pending is null || _pending.Token != token)
            throw new InvalidOperationException("Unexpected material transfer in changed fields.");
        FireSimStepCoordinator.ApplyMaterial(_before!, _pending, stationary: false);
        // Ownership can change the packed fuel without any simulation delta.
        if (_editedPages is not null)
            foreach (var cell in _pending.Cells) _editedPages.Add(PublishedPages<ushort>.PageIndex(cell.CellIndex));
        _pending = null;
    }

    internal void RequireComplete()
    {
        if (_pending is not null)
            throw new InvalidOperationException("Missing material transfer in changed fields.");
    }

    internal bool StaticMaterialChanged { get; private set; }
    public bool Enabled => _before is not null;

    public void Apply(int index, uint oldWord, uint newWord, uint target, uint slot)
    {
        var field = _before ?? throw new InvalidOperationException("No prior field for this step.");
        if ((uint)index >= (uint)field.Cells.Length || oldWord == newWord ||
            field.TargetIds[index] != target || field.SlotIds[index] != slot ||
            (field.Cells[index] | (field.TransportFields[index] << 16)) != oldWord)
            throw new InvalidOperationException("Changed field does not match the previous simulation step.");
        StaticMaterialChanged |= ((oldWord ^ newWord) & FireSimMaterialHandoffProtocol.StaticCellMask) != 0;
        field.Cells[index] = (ushort)(newWord & 0xffffu);
        _editedPages?.Add(PublishedPages<ushort>.PageIndex(index));
        if ((oldWord >> 16) != (newWord >> 16)) field.TransportFields[index] = newWord >> 16;
    }
}
