namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornNativeMaterialRegistry
{
    // Only private dictionaries with immutable, previously published values.
    // Never sample live entities or guess which changes the next tick will see.
    private RegistryCopy? _copy;
    internal int PreparedRows => _copy?.Count ?? 0;
    internal int SourceRows => _entries.Count + _cells.Count;

    internal int PrepareCopy(int budget)
    {
        if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        if (PreparedRows == SourceRows) return 0;
        _copy ??= new(this);
        return _copy.Advance(budget);
    }

    private RegistryCopy? TakeCopy()
    {
        var copy = _copy;
        _copy = null; // No second plan can mutate these dictionaries, even on failure.
        copy?.Advance(int.MaxValue);
        return copy;
    }

    private sealed class RegistryCopy
    {
        private Dictionary<Guid, Entry>.Enumerator _entries;
        private Dictionary<int, TimberbornResolvedMaterialCell>.Enumerator _cells;
        private readonly int _entryCount;
        private readonly int _cellCount;
        internal Dictionary<Guid, Entry> Entries { get; }
        internal Dictionary<int, TimberbornResolvedMaterialCell> Cells { get; }
        internal int Count => Entries.Count + Cells.Count;

        internal RegistryCopy(TimberbornNativeMaterialRegistry source)
        {
            _entries = source._entries.GetEnumerator();
            _cells = source._cells.GetEnumerator();
            _entryCount = source._entries.Count;
            _cellCount = source._cells.Count;
            // Leave room for a few arrivals without resizing at the boundary.
            Entries = new(_entryCount + 8);
            Cells = new(_cellCount + 8);
        }

        internal int Advance(int budget)
        {
            int before = Count;
            while (Entries.Count < _entryCount && Count - before < budget)
            {
                if (!_entries.MoveNext()) throw new InvalidOperationException("Incomplete fuel entries.");
                var pair = _entries.Current;
                Entries.Add(pair.Key, pair.Value);
            }
            while (Cells.Count < _cellCount && Count - before < budget)
            {
                if (!_cells.MoveNext()) throw new InvalidOperationException("Incomplete fuel cells.");
                var pair = _cells.Current;
                Cells.Add(pair.Key, pair.Value);
            }
            return Count - before;
        }
    }
}
