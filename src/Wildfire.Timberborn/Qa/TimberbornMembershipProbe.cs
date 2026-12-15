#if WILDFIRE_MEMBERSHIP_PROBE
using System.Runtime.CompilerServices;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly MembershipProbe Membership = new();

    internal void RecordMembership(EntityComponent entity, bool created) => Membership.Record(entity, created);
    internal void ClearMembership() => Membership.Reset();

    // Compare native events with the actual settled set of admitted bodies.
    // Callbacks retain references only. Never consult deleted game objects.
    private sealed class MembershipProbe : IEqualityComparer<EntityComponent>
    {
        private readonly HashSet<EntityComponent> _created;
        private readonly HashSet<EntityComponent> _deleted;
        private BodyCheck[]? _before;

        internal MembershipProbe()
        {
            _created = new(this);
            _deleted = new(this);
        }

        public bool Equals(EntityComponent? x, EntityComponent? y) => ReferenceEquals(x, y);
        public int GetHashCode(EntityComponent value) => RuntimeHelpers.GetHashCode(value);

        internal void Record(EntityComponent entity, bool created)
        {
            lock (_created)
                if (_before is not null) (created ? _created : _deleted).Add(entity);
        }

        internal void Reset()
        {
            lock (_created)
            {
                _before = null;
                _created.Clear();
                _deleted.Clear();
            }
        }

        internal string Compare(BodyCheck[] bodies)
        {
            lock (_created)
            {
                int added = 0, removed = 0, missedAdds = 0, missedRemovals = 0;
                var changes = new List<string>();
                if (_before is { } before && !ReferenceEquals(before, bodies))
                {
                    int a = 0, b = 0;
                    while (a < before.Length || b < bodies.Length)
                    {
                        int order = a == before.Length ? 1 : b == bodies.Length ? -1 :
                            before[a].Identity.Id.CompareTo(bodies[b].Identity.Id);
                        bool rebound = order == 0 && !ReferenceEquals(before[a].Entity, bodies[b].Entity);
                        if (order < 0 || rebound)
                        {
                            removed++;
                            changes.Add("-" + before[a].Facts.Body.Family);
                            if (!_deleted.Contains(before[a].Entity)) missedRemovals++;
                        }
                        if (order > 0 || rebound)
                        {
                            added++;
                            changes.Add("+" + bodies[b].Facts.Body.Family);
                            if (!_created.Contains(bodies[b].Entity)) missedAdds++;
                        }
                        if (order <= 0) a++;
                        if (order >= 0) b++;
                    }
                }
                var result = $" member_seed={_before is null} member_count={bodies.Length} member_created={_created.Count} member_deleted={_deleted.Count} member_added={added} member_removed={removed} missed_added={missedAdds} missed_removed={missedRemovals}";
                result += " member_changes=" + (changes.Count == 0 ? "none" : string.Join(",", changes));
                _before = bodies;
                _created.Clear();
                _deleted.Clear();
                return result;
            }
        }
    }
}

public sealed class TimberbornMembershipListener : ILoadableSingleton, IUnloadableSingleton
{
    private readonly EventBus _events;
    private readonly TimberbornInitialWorldProjectionProvider _capture;

    public TimberbornMembershipListener(EventBus events, TimberbornOwnedRuntimeDependencies runtime)
    {
        _events = events;
        _capture = runtime.Capture;
    }

    public void Load() => _events.Register(this);
    public void Unload()
    {
        _events.Unregister(this);
        _capture.ClearMembership();
    }

    [OnEvent]
    public void OnCreated(EntityInitializedEvent e) => _capture.RecordMembership(e.Entity, true);

    [OnEvent]
    public void OnDeleted(EntityDeletedEvent e) => _capture.RecordMembership(e.Entity, false);
}
#endif
