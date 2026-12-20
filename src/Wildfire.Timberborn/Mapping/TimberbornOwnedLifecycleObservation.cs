using Wildfire.Core;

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

    // Called only on a reconciled field, immediately after WithUpdates
    // checked placement and generation and resolved the changed footprints.
    // Restocking can change the desired fuel and hazard without transferring
    // any live slot. Replacing the slot would refill spent fuel.
    internal bool KeepsBuildingSlots(TimberbornNativeMaterialRegistry prior,
        TimberbornNativeMaterialRegistry next, FireSimSnapshot field)
    {
        if (RefreshBaseline || Buildings == 0 || Buildings != MaterialChanges.Count ||
            !ReferenceEquals(prior.Baseline, next.Baseline) ||
            !ReferenceEquals(prior.CaptureBindings(), next.CaptureBindings())) return false;
        foreach (var body in MaterialChanges)
        {
            if (body.Shape is not (TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile))
                return false;
            foreach (var slot in body.Footprint)
            {
                int cell = slot.CellIndex;
                if (!prior.DesiredCells.TryGetValue(cell, out var before) ||
                    !next.DesiredCells.TryGetValue(cell, out var after) ||
                    before.Contributors.Count != 1 || after.Contributors.Count != 1 ||
                    after.Owner is not { } owner || owner.EntityId != body.EntityId ||
                    before.Owner != owner || !next.IsBound(owner) ||
                    field.TargetIds[cell] != owner.TargetId || field.SlotIds[cell] != owner.SlotId)
                    return false;
            }
        }
        return true;
    }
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

    // Native admission has just confirmed every current body against the registry.
    // The immutable declaration capture proves their exact sorted IDs, including
    // owners with no inventory. A stock or growth refresh can keep that order.
    // Any historical ID outside the body set still needs a live query every time.
    private sealed record PresencePlan(IReadOnlyList<Guid> Ids, TimberbornInventoryDeclarationCapture Order,
        KeyValuePair<Guid, TimberbornOwnedBodyPresence>[] Rows, int[] Other)
    {
        internal TimberbornOwnedConsequenceSnapshot? VerifiedHistory { get; set; }
    }

    private readonly PresencePlan? _plan;

    private TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current, PresencePlan plan)
    {
        Current = current;
        _plan = plan;
        _presence = plan.Rows;
    }

    internal sealed class VerifiedPresence
    {
        private PresencePlan? _last;

        internal TimberbornOwnedLifecycleObservation Capture(TimberbornOwnedRestoreObservation current,
            IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observeOther)
        {
            var bodies = current.CurrentWorld.Bodies;
            var prior = _last;
            bool canonical = ReferenceEquals(current.RetainedBodies, bodies) && OwnedHistoryAssociation.IsPublishedOrder(ids);
            var rows = prior is not null && prior.Rows.Length == ids.Count
                ? prior.Rows : new KeyValuePair<Guid, TimberbornOwnedBodyPresence>[ids.Count];

            void Record(int index, Guid id, TimberbornOwnedBodyPresence value)
            {
                if (ReferenceEquals(rows, prior?.Rows))
                {
                    if (rows[index].Key == id && rows[index].Value == value) return;
                    rows = (KeyValuePair<Guid, TimberbornOwnedBodyPresence>[])rows.Clone();
                }
                rows[index] = new(id, value);
            }

            int[] other;
            if (canonical && prior is not null && ReferenceEquals(prior.Ids, ids) &&
                ReferenceEquals(prior.Order, current.InventoryDeclarations))
            {
                other = prior.Other;
                foreach (int i in other) Record(i, ids[i], observeOther(ids[i]));
                if (ReferenceEquals(rows, prior.Rows)) return new(current, prior);
            }
            else
            {
                List<int>? missing = null;
                int next = 0;
                for (int i = 0; i < ids.Count; i++)
                {
                    var id = ids[i];
                    while (next < bodies.Count && bodies[next].EntityId.CompareTo(id) < 0) next++;
                    if (next < bodies.Count && bodies[next].EntityId == id)
                        Record(i, id, TimberbornOwnedBodyPresence.Live);
                    else
                    {
                        if (canonical) (missing ??= new()).Add(i);
                        Record(i, id, observeOther(id));
                    }
                }
                other = missing?.ToArray() ?? Array.Empty<int>();
            }

            if (!canonical) return new(current, rows);
            var plan = new PresencePlan(ids, current.InventoryDeclarations, rows, other);
            var observation = new TimberbornOwnedLifecycleObservation(current, rows, plan);
            _last = plan;
            return observation;
        }
    }

    // Take ownership only of a private copy. Dispatch already supplies sorted
    // IDs from the history. Independent reads can arrive in any order.
    private TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        KeyValuePair<Guid, TimberbornOwnedBodyPresence>[] presence, PresencePlan? plan = null)
    {
        _plan = plan;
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
    internal void RequireSameMembership(TimberbornOwnedConsequenceSnapshot history)
    {
#if !WILDFIRE_VERIFY_PROJECTION
        if (_plan is not null && ReferenceEquals(_plan.VerifiedHistory, history)) return;
#endif
        ValidateMembership(history, null);
        if (_plan is not null) _plan.VerifiedHistory = history;
    }

    internal readonly record struct Retirement(int OwnerIndex, int DamageIndex, string TargetKey);

    internal sealed class MembershipChanges
    {
        internal List<int> Arrivals { get; } = new();
        internal List<Retirement> Retirements { get; } = new();
        internal bool Changed => Arrivals.Count != 0 || Retirements.Count != 0;
    }

    internal MembershipChanges FindMembershipChanges(TimberbornOwnedConsequenceSnapshot history)
    {
        var changes = new MembershipChanges();
        ValidateMembership(history, changes);
        return changes;
    }

    // A missing destination forbids changes. Record arrivals by current index
    // and retirements by prior index while both sequences are in Guid order.
    private void ValidateMembership(TimberbornOwnedConsequenceSnapshot history, MembershipChanges? changes)
    {
        if (_presence.Length != history.Owners.Count)
            throw new ArgumentException("Every historical owner requires current native presence evidence.");
        var bodies = Current.RetainedBodies;
        int index = 0, damageIndex = 0;
        for (int i = 0; i < history.Owners.Count; i++)
        {
            var owner = history.Owners[i];
            var presence = PresenceAt(i, owner.EntityId);
            while (changes is not null && index < bodies.Count && bodies[index].EntityId.CompareTo(owner.EntityId) < 0)
                changes.Arrivals.Add(index++);
            bool observed = index < bodies.Count && bodies[index].EntityId == owner.EntityId;
            bool retained = owner.Retention == OwnedBodyRetention.RetainedBody;
            if (!retained && presence != TimberbornOwnedBodyPresence.Absent)
                throw new NotSupportedException("A retired native identity cannot reappear.");
            if (presence != (observed ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent))
                throw new NotSupportedException("Native owner is neither completely observed nor confirmed absent; lifecycle admission is incomplete.");
            if (changes is null && retained != observed)
                throw new NotSupportedException("Reusing a material layout requires unchanged native membership.");
            if (observed) index++;
            else if (retained) changes!.Retirements.Add(new(i, damageIndex, owner.TargetKey.StableId));
            // A historical owner keeps its identity after removal, but only
            // owners live at the previous step have a damage record.
            if (retained) damageIndex++;
        }
        if (changes is null)
        {
            if (index != bodies.Count)
                throw new NotSupportedException("Reusing a material layout cannot admit new bodies.");
            return;
        }
        while (index < bodies.Count) changes.Arrivals.Add(index++);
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
