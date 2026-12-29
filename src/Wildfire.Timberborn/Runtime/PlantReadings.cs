using System.Buffers;

namespace Wildfire.Timberborn.Runtime;

// Scratch space for one guarded walk in the previous projection's Guid order.
// A new walk starts empty. Only the game thread writes, and no staged result
// may be used until both binding readers have joined and the slot is admitted.
internal sealed class PlantReadings : IDisposable
{
    private readonly record struct Row(TimberbornInitialMaterialBody Body, TimberbornRetainedBodyObservation? State);
    private Row[] _rows;

    internal PlantReadings(int count)
    {
        _rows = ArrayPool<Row>.Shared.Rent(count);
        Array.Clear(_rows, 0, count);
    }

    public void Dispose()
    {
        var rows = _rows;
        _rows = Array.Empty<Row>();
        if (rows.Length > 0) ArrayPool<Row>.Shared.Return(rows, clearArray: true);
    }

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
