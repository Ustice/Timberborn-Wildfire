using State = Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorStateEntry;

namespace Wildfire.Timberborn.Beavers;

// Recovery callbacks follow the order residents entered this session's
// history. A reload establishes that order from the saved entries again.
internal sealed class BeaverExposureHistory
{
    internal readonly record struct Entry(int Order, State State)
    {
        internal bool NeedsRecovery => State.IsExposed || State.ConsecutiveExposedSamples > 0 ||
            State.ConsecutiveFireHeatExposedSamples > 0;
    }

    private readonly Dictionary<string, Entry> _residents = new(StringComparer.Ordinal);
    internal int Count => _residents.Count;
    internal IEnumerable<State> States => _residents.Values.Select(static entry => entry.State);
    internal State? Find(string id) => _residents.TryGetValue(id, out var entry) ? entry.State : null;
    internal bool TryFindRecovery(string id, out Entry entry) =>
        _residents.TryGetValue(id, out entry) && entry.NeedsRecovery;

    internal void Record(State state)
    {
        int order = _residents.TryGetValue(state.BeaverId, out var prior) ? prior.Order : Count;
        _residents[state.BeaverId] = new(order, state);
    }

    internal void Clear() => _residents.Clear();

    internal TimberbornBeaverFieldBehaviorSnapshot Capture() =>
        new(TimberbornBeaverFieldBehaviorSnapshot.CurrentPersistenceVersion,
            States.OrderBy(static entry => entry.BeaverId, StringComparer.Ordinal).ToArray());

    internal void Restore(TimberbornBeaverFieldBehaviorSnapshot? snapshot)
    {
        Clear();
        if (snapshot?.PersistenceVersion != TimberbornBeaverFieldBehaviorSnapshot.CurrentPersistenceVersion) return;
        foreach (var state in snapshot.Entries)
            if (state.PersistenceVersion == State.CurrentPersistenceVersion && !string.IsNullOrWhiteSpace(state.BeaverId))
                _residents.TryAdd(state.BeaverId, new(Count, state));
    }
}
