namespace Wildfire.Timberborn.FireBell;

// Only completed buildings register. District membership, staffing and
// participation can change independently and are read at the point of use.
public sealed class FireBellRoster
{
    internal Members<FireBellStation> Bells { get; } = new();
    internal Members<FireBrigadeWorkplace> Workplaces { get; } = new();

    internal sealed class Members<T> where T : class
    {
        private readonly Dictionary<Guid, T> _members = new();
        private T[]? _snapshot;

        // A callback may finish or remove a building while an offer is being checked.
        internal T[] Snapshot => _snapshot ??= _members.Values.ToArray();

        internal void Register(Guid id, T member)
        {
            if (_members.TryGetValue(id, out var prior) && ReferenceEquals(prior, member)) return;
            _members[id] = member;
            _snapshot = null;
        }

        internal void Remove(Guid id, T member)
        {
            if (!_members.TryGetValue(id, out var current) || !ReferenceEquals(current, member)) return;
            _members.Remove(id);
            _snapshot = null;
        }

        internal void Clear()
        {
            _members.Clear();
            _snapshot = null;
        }
    }
}
