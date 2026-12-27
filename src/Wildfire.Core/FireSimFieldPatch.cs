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
    private readonly HashSet<int>? _airPages;
    private FireSimMaterialHandoffReceipt? _pending;

    internal FireSimFieldPatch(FireSimSnapshot before, FireSimMaterialHandoffReceipt? pending,
        HashSet<int>? airPages)
    {
        _before = before;
        _airPages = airPages;
        _pending = pending;
    }

    public void Transfer(uint token)
    {
        if (_pending is null || _pending.Token != token)
            throw new InvalidOperationException("Unexpected material transfer in changed fields.");
        FireSimStepCoordinator.ApplyMaterial(_before!, _pending, stationary: false);
        _pending = null;
    }

    internal void RequireComplete()
    {
        if (_pending is not null)
            throw new InvalidOperationException("Missing material transfer in changed fields.");
    }

    public bool Enabled => _before is not null;

    public void Apply(int index, uint oldWord, uint newWord, uint target, uint slot)
    {
        var field = _before ?? throw new InvalidOperationException("No prior field for this step.");
        if ((uint)index >= (uint)field.Cells.Length || oldWord == newWord ||
            field.TargetIds[index] != target || field.SlotIds[index] != slot ||
            (field.Cells[index] | (field.TransportFields[index] << 16)) != oldWord)
            throw new InvalidOperationException("Changed field does not match the previous simulation step.");
        field.Cells[index] = (ushort)(newWord & 0xffffu);
        if ((oldWord >> 16) == (newWord >> 16)) return;
        field.TransportFields[index] = newWord >> 16;
        _airPages?.Add(PublishedPages<uint>.PageIndex(index));
    }
}
