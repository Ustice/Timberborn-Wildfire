namespace Wildfire.Timberborn.Mapping;

// First failed reuse check, not a count of all simultaneous changes.
internal enum MaterialLayoutChange
{
    None, FirstRead, Session, Membership, Placement, Yield, YieldAvailability, YieldAmount,
    Inventory, MaterialContents, Exclusion, Sources,
    Environment, Retained, Lifecycle, Harvest
}

// Valid only when the complete comparison succeeds. Otherwise the caller
// discards this list and builds the entire world from the current observation.
internal sealed class MaterialLayoutUpdates
{
    internal List<TimberbornInitialMaterialBody> MaterialChanges { get; } = new();
    internal int Plants { get; private set; }
    internal int Piles { get; private set; }
    internal int Buildings => MaterialChanges.Count - Plants - Piles;

    internal void RefreshMaterial(TimberbornInitialMaterialBody body)
    {
        MaterialChanges.Add(body);
        if (body.Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop) Plants++;
        else if (body.Shape == TimberbornInitialBodyShape.RecoveredGoodStack) Piles++;
    }

    internal bool RefreshBaseline { get; set; }
    internal bool Any => RefreshBaseline || MaterialChanges.Count != 0;
}

/// <summary>Complete current world plus exact registry presence for every historical owner.</summary>
internal sealed class TimberbornOwnedLifecycleObservation
{
    private readonly KeyValuePair<Guid, TimberbornOwnedBodyPresence>[] _presence;

    internal TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        IEnumerable<KeyValuePair<Guid, TimberbornOwnedBodyPresence>> historicalPresence)
        : this(current, historicalPresence.ToArray()) { }

    internal static TimberbornOwnedLifecycleObservation Capture(TimberbornOwnedRestoreObservation current,
        IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observe)
    {
        var presence = new KeyValuePair<Guid, TimberbornOwnedBodyPresence>[ids.Count];
        for (int i = 0; i < presence.Length; i++)
        {
            var id = ids[i];
            presence[i] = new(id, observe(id));
        }
        return new(current, presence);
    }

    // Only the guarded read has already resolved each live body against
    // the registry. Query every other identity afresh, even after a match.
    internal sealed class VerifiedPresence
    {
        private KeyValuePair<Guid, TimberbornOwnedBodyPresence>[] _last =
            Array.Empty<KeyValuePair<Guid, TimberbornOwnedBodyPresence>>();

        internal TimberbornOwnedLifecycleObservation Capture(TimberbornOwnedRestoreObservation current,
            IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observeOther)
        {
            var bodies = current.CurrentWorld.Bodies;
            var rows = ids.Count == _last.Length ? _last : new KeyValuePair<Guid, TimberbornOwnedBodyPresence>[ids.Count];
            int next = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                // An out-of-order input may require an extra registry query.
                while (next < bodies.Count && bodies[next].EntityId.CompareTo(id) < 0) next++;
                var value = next < bodies.Count && bodies[next].EntityId == id
                    ? TimberbornOwnedBodyPresence.Live : observeOther(id);
                if (ReferenceEquals(rows, _last))
                {
                    if (rows[i].Key == id && rows[i].Value == value) continue;
                    rows = (KeyValuePair<Guid, TimberbornOwnedBodyPresence>[])_last.Clone();
                }
                rows[i] = new(id, value);
            }
            var observation = new TimberbornOwnedLifecycleObservation(current, rows);
            _last = rows;
            return observation;
        }
    }

    // Take ownership only of a private copy. Dispatch already supplies sorted
    // IDs from the history. Independent reads can arrive in any order.
    private TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        KeyValuePair<Guid, TimberbornOwnedBodyPresence>[] presence)
    {
        Current = current ?? throw new ArgumentNullException(nameof(current));
        for (int i = 1; i < presence.Length; i++)
            if (presence[i - 1].Key.CompareTo(presence[i].Key) > 0)
            {
                Array.Sort(presence, static (a, b) => a.Key.CompareTo(b.Key));
                break;
            }
        for (int i = 0; i < presence.Length; i++)
        {
            var pair = presence[i];
            if (pair.Key == Guid.Empty || (i > 0 && presence[i - 1].Key == pair.Key) ||
                pair.Value is < TimberbornOwnedBodyPresence.Absent or > TimberbornOwnedBodyPresence.InvalidNativeReference)
                throw new ArgumentException("Historical native presence requires unique exact identities and valid states.");
        }
        _presence = presence;
    }

    internal TimberbornOwnedRestoreObservation Current { get; }

    internal TimberbornOwnedBodyPresence PresenceAt(int index, Guid id) =>
        _presence[index].Key == id ? _presence[index].Value :
            throw new ArgumentException("Every historical owner requires current native presence evidence.");

    /// <summary>After exact native body, membership and environment revalidation in the same scope,
    /// reread the remaining lifecycle facts without rebuilding the complete world observation.</summary>
    internal void RequireLifecycleUnchanged(
        Func<TimberbornInitialMaterialBody, TimberbornBodyInventoryDeclarations, TimberbornRetainedBodyObservation> readState,
        Func<Guid, TimberbornOwnedBodyPresence> readPresence)
    {
        for (int index = 0; index < Current.RetainedBodies.Count; index++)
            if (!Current.States[index].SameReadings(readState(Current.RetainedBodies[index], Current.InventoryDeclarations.Bodies[index])))
                throw new InvalidOperationException("Native lifecycle state changed during material planning.");
        foreach (var pair in _presence)
            if (readPresence(pair.Key) != pair.Value)
                throw new InvalidOperationException("Historical native presence changed during material planning.");
    }

    // The history supplied to a read predates any births in that read. On reuse compare
    // the freshly observed presence with the committed history, never the old input keys.
    // Both lists are unique and sorted. Only a membership rebuild may admit or retire bodies.
    internal void RequireSameMembership(TimberbornOwnedConsequenceSnapshot history) =>
        ValidateMembership(history, null);

    internal (bool Changed, IReadOnlyList<int> Arrivals) FindMembershipChanges(TimberbornOwnedConsequenceSnapshot history)
    {
        var arrivals = new List<int>();
        bool changed = ValidateMembership(history, arrivals);
        return (changed, arrivals.AsReadOnly());
    }

    // A missing destination forbids changes. Otherwise collect indexes in the
    // current observation while matching the historical identities, including gaps.
    private bool ValidateMembership(TimberbornOwnedConsequenceSnapshot history, List<int>? arrivals)
    {
        if (_presence.Length != history.Owners.Count)
            throw new ArgumentException("Every historical owner requires current native presence evidence.");
        var bodies = Current.RetainedBodies;
        int index = 0;
        bool retired = false;
        for (int i = 0; i < history.Owners.Count; i++)
        {
            var owner = history.Owners[i];
            var presence = PresenceAt(i, owner.EntityId);
            while (arrivals is not null && index < bodies.Count && bodies[index].EntityId.CompareTo(owner.EntityId) < 0)
                arrivals.Add(index++);
            bool observed = index < bodies.Count && bodies[index].EntityId == owner.EntityId;
            bool retained = owner.Retention == OwnedBodyRetention.RetainedBody;
            if (!retained && presence != TimberbornOwnedBodyPresence.Absent)
                throw new NotSupportedException("A retired native identity cannot reappear.");
            if (presence != (observed ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent))
                throw new NotSupportedException("Native owner is neither completely observed nor confirmed absent; lifecycle admission is incomplete.");
            if (arrivals is null && retained != observed)
                throw new NotSupportedException("Reusing a material layout requires unchanged native membership.");
            if (observed) index++;
            else if (retained) retired = true;
        }
        if (arrivals is null)
        {
            if (index != bodies.Count)
                throw new NotSupportedException("Reusing a material layout cannot admit new bodies.");
            return false;
        }
        while (index < bodies.Count) arrivals.Add(index++);
        return retired || arrivals.Count != 0;
    }

    internal bool SameReadings(TimberbornOwnedLifecycleObservation other) => Current.SameReadings(other.Current) && SamePresence(other);
    private bool SamePresence(TimberbornOwnedLifecycleObservation other)
    {
        if (_presence.Length != other._presence.Length) return false;
        for (int i = 0; i < _presence.Length; i++)
            if (_presence[i].Key != other._presence[i].Key || _presence[i].Value != other._presence[i].Value)
                return false;
        return true;
    }
}
