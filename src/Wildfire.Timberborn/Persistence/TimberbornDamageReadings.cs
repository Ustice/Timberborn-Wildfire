using System.Collections.ObjectModel;

namespace Wildfire.Timberborn.Persistence;

/// <summary>Immutable damage rows from the last lifecycle read. Check every
/// current value, including the tick, even when the service itself is reused.</summary>
internal sealed class TimberbornDamageReadings
{
    // Independent snapshots may wrap a mutable array. Only this reader owns
    // the backing array and copies it before changing even a single row.
    private sealed class CapturedRows : ReadOnlyCollection<TimberbornBurnDamagePersistenceEntry>
    {
        internal CapturedRows(TimberbornBurnDamagePersistenceEntry[] rows) : base(rows) { }
    }

    internal static bool IsCaptured(TimberbornConsequencePersistenceSnapshot snapshot) =>
        snapshot.BurnDamageStates is CapturedRows;

    private TimberbornBurnDamagePersistenceEntry[] _rows = Array.Empty<TimberbornBurnDamagePersistenceEntry>();
    private TimberbornConsequencePersistenceSnapshot? _snapshot;

    internal TimberbornConsequencePersistenceSnapshot Capture(TimberbornBurnDamageService damage)
    {
        var states = damage.States;
        var next = _rows.Length == states.Count ? _rows : new TimberbornBurnDamagePersistenceEntry[states.Count];
        int index = 0;
        foreach (var state in states.Values)
        {
            var old = index < _rows.Length ? _rows[index] : null;
            if (old is not null && old.TargetKey == state.TargetKey.StableId &&
                old.DamageTaken == state.DamageTaken && old.LastDamagedTick == state.LastDamagedTick)
            {
                if (!ReferenceEquals(next, _rows)) next[index] = old;
            }
            else
            {
                if (ReferenceEquals(next, _rows)) next = (TimberbornBurnDamagePersistenceEntry[])_rows.Clone();
                next[index] = new(state.TargetKey.StableId, state.DamageTaken, state.LastDamagedTick);
            }
            index++;
        }
        if (_snapshot is not null && ReferenceEquals(next, _rows)) return _snapshot;
        _rows = next;
        return _snapshot = new(new CapturedRows(next));
    }
}
