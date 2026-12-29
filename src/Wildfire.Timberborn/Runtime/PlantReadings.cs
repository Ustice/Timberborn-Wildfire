namespace Wildfire.Timberborn.Runtime;

// Scratch space for one guarded walk in the previous projection's Guid order.
// A new walk starts empty. Only the game thread writes, and no staged result
// may be used until both binding readers have joined and the slot is admitted.
internal sealed class PlantReadings
{
    private readonly record struct Row(TimberbornInitialMaterialBody Body, TimberbornRetainedBodyObservation? State);
    private readonly Row[] _rows;

    internal PlantReadings(int count) => _rows = new Row[count];

    internal void Clear() => Array.Clear(_rows, 0, _rows.Length);

    internal void Set(int slot, TimberbornInitialMaterialBody body, TimberbornRetainedBodyObservation? state) =>
        _rows[slot] = new(body, state);

    internal TimberbornRetainedBodyObservation? Find(int slot, TimberbornInitialMaterialBody body)
    {
        var row = _rows[slot];
        if (row.State is null) return null;
        if (!ReferenceEquals(row.Body, body))
            throw new InvalidOperationException("Staged plant reading belongs to another body.");
        return row.State;
    }
}
