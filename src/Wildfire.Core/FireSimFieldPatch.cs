namespace Wildfire.Core;

/// <summary>Opt in only when simulation emits every fire or atmospheric
/// change with its prior value and never edits material or identity planes.
/// The coordinator applies any isolated material receipt before decoding simulation changes.</summary>
public interface IFireSimFieldDeltaBackend : IFireSimSnapshotBackend
{
    bool ReportsTransport { get; }
    CellDelta[] ReadDeltas(uint tick, FireSimFieldPatch patch);
}

/// <summary>Synchronous access to one previously validated planning field.
/// A backend can report changes but cannot retain the field or edit ownership.</summary>
public readonly ref struct FireSimFieldPatch
{
    private readonly FireSimSnapshot? _before;
    internal FireSimFieldPatch(FireSimSnapshot before) => _before = before;
    public bool Enabled => _before is not null;

    public void Apply(int index, uint oldWord, uint newWord, uint target, uint slot)
    {
        var field = _before ?? throw new InvalidOperationException("No prior field for this step.");
        if ((uint)index >= (uint)field.Cells.Length || oldWord == newWord ||
            field.TargetIds[index] != target || field.SlotIds[index] != slot ||
            (field.Cells[index] | (field.TransportFields[index] << 16)) != oldWord)
            throw new InvalidOperationException("Changed field does not match the previous simulation step.");
        field.Cells[index] = (ushort)(newWord & 0xffffu);
        field.TransportFields[index] = newWord >> 16;
    }
}
