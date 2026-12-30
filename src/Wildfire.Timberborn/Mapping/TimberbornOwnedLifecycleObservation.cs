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

    // Keep the lookup out of the owner loop's closure. Usually only
    // one or two bodies changed in this observation.
    internal bool ChangesMaterial(Guid entityId)
    {
        foreach (var body in MaterialChanges)
            if (body.EntityId == entityId) return true;
        return false;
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
            if (!KeepsBuildingOwner(body, prior, next, field)) return false;
        return true;
    }

    internal static bool KeepsBuildingOwner(TimberbornInitialMaterialBody body,
        TimberbornNativeMaterialRegistry prior, TimberbornNativeMaterialRegistry next, FireSimSnapshot field)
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
                !owner.MatchesSlot(field, cell))
                return false;
        }
        return true;
    }
}

/// <summary>Complete current world plus exact registry presence for every historical owner.</summary>
internal sealed class TimberbornOwnedLifecycleObservation
{
    private readonly IReadOnlyList<Guid> _ids;
    private readonly TimberbornOwnedBodyPresence[] _presence;
    private readonly PresencePlan? _plan;
    internal TimberbornOwnedRestoreObservation Current { get; }

    internal TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        IEnumerable<KeyValuePair<Guid, TimberbornOwnedBodyPresence>> historicalPresence)
    {
        Current = current ?? throw new ArgumentNullException(nameof(current));
        var rows = historicalPresence.ToArray();
        var keys = Array.ConvertAll(rows, static row => row.Key);
        _presence = Array.ConvertAll(rows, static row => RequireValid(row.Value));
        OrderIndependent(keys, _presence);
        _ids = keys;
    }

    internal static TimberbornOwnedLifecycleObservation Capture(TimberbornOwnedRestoreObservation current,
        IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observe)
    {
        // Snapshot the caller's order before the first native callback.
        var keys = ids.ToArray();
        var values = new TimberbornOwnedBodyPresence[keys.Length];
        for (int i = 0; i < keys.Length; i++) values[i] = RequireValid(observe(keys[i]));
        return new(current, keys, values);
    }

    private TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current, Guid[] keys,
        TimberbornOwnedBodyPresence[] values)
    {
        Current = current ?? throw new ArgumentNullException(nameof(current));
        OrderIndependent(keys, values);
        _ids = keys;
        _presence = values;
    }

    // Only private copies enter here. A restore can supply any order.
    private static void OrderIndependent(Guid[] keys, TimberbornOwnedBodyPresence[] values)
    {
        int next = 1;
        while (next < keys.Length && keys[next - 1].CompareTo(keys[next]) < 0) next++;
        if (next < keys.Length)
        {
            Array.Sort(keys, values);
            for (int i = 1; i < keys.Length; i++)
                if (keys[i - 1] == keys[i]) throw new ArgumentException("Duplicate historical owner identity.");
        }
        if (keys.Length != 0 && keys[0] == Guid.Empty)
            throw new ArgumentException("Historical presence requires nonempty identities.");
    }

    private static TimberbornOwnedBodyPresence RequireValid(TimberbornOwnedBodyPresence value) =>
        value is >= TimberbornOwnedBodyPresence.Absent and <= TimberbornOwnedBodyPresence.InvalidNativeReference
            ? value : throw new ArgumentException("Historical native presence requires a valid state.");

    private TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current, PresencePlan plan)
    {
        Current = current;
        _plan = plan;
        _ids = plan.Ids;
        _presence = plan.Values;
    }

    // Both orders are unique and sorted by identity. Missing positions index
    // the history and still need native evidence. Arrivals index current bodies.
    private readonly record struct BodyPositions(int[] Missing, IReadOnlyList<int> Arrivals)
    {
        internal static BodyPositions Compare(IReadOnlyList<Guid> ids, TimberbornInventoryDeclarationCapture order)
        {
            var bodies = order.Rows;
            List<int>? missing = null, arrivals = null;
            int prior = 0, current = 0, count = ids.Count;
            while (prior < count && current < bodies.Length)
            {
                int comparison = ids[prior].CompareTo(bodies[current].EntityId);
                if (comparison < 0) (missing ??= new()).Add(prior++);
                else if (comparison > 0) (arrivals ??= new()).Add(current++);
                else { prior++; current++; }
            }
            while (prior < count) (missing ??= new()).Add(prior++);
            while (current < bodies.Length) (arrivals ??= new()).Add(current++);
            return new(missing?.ToArray() ?? Array.Empty<int>(),
                arrivals is null ? Array.Empty<int>() : new PublishedRows<int>(arrivals.ToArray()));
        }
    }

    private sealed record PresencePlan(IReadOnlyList<Guid> Ids, TimberbornInventoryDeclarationCapture Order,
        TimberbornOwnedBodyPresence[] Values, BodyPositions Positions)
    {
        internal TimberbornOwnedConsequenceSnapshot? VerifiedHistory { get; set; }

        internal static PresencePlan Capture(IReadOnlyList<Guid> ids, TimberbornInventoryDeclarationCapture order,
            Func<Guid, TimberbornOwnedBodyPresence> observeOther)
        {
            var positions = BodyPositions.Compare(ids, order);
            var values = new TimberbornOwnedBodyPresence[ids.Count];
            Array.Fill(values, TimberbornOwnedBodyPresence.Live);
            foreach (int i in positions.Missing) values[i] = RequireValid(observeOther(ids[i]));
            return new(ids, order, values, positions);
        }

        // Read every missing ID on every dispatch. A changed answer owns a
        // new array and must qualify for membership again, even for one ID.
        internal PresencePlan Refresh(Func<Guid, TimberbornOwnedBodyPresence> observeOther)
        {
            TimberbornOwnedBodyPresence[]? changed = null;
            foreach (int i in Positions.Missing)
            {
                var value = RequireValid(observeOther(Ids[i]));
                if (value == Values[i]) continue;
                changed ??= (TimberbornOwnedBodyPresence[])Values.Clone();
                changed[i] = value;
            }
            return changed is null ? this : new(Ids, Order, changed, Positions);
        }
    }

    internal sealed class VerifiedPresence
    {
        private PresencePlan? _last;

        internal TimberbornOwnedLifecycleObservation Capture(TimberbornOwnedRestoreObservation current,
            IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observeOther)
        {
            var bodies = current.CurrentWorld.Bodies;
            if (!ReferenceEquals(current.RetainedBodies, bodies) || !OwnedHistoryAssociation.IsPublishedOrder(ids))
                return ReadIndependent(current, ids, observeOther);

            var prior = _last;
            var order = current.InventoryDeclarations;
            _last = prior is not null && ReferenceEquals(prior.Ids, ids) && ReferenceEquals(prior.Order, order)
                ? prior.Refresh(observeOther)
                : PresencePlan.Capture(ids, order, observeOther);
            return new(current, _last);
        }

        private static TimberbornOwnedLifecycleObservation ReadIndependent(TimberbornOwnedRestoreObservation current,
            IReadOnlyList<Guid> ids, Func<Guid, TimberbornOwnedBodyPresence> observeOther) =>
            TimberbornOwnedLifecycleObservation.Capture(current, ids, id =>
                NativeFieldOrder.Find(current.CurrentWorld.Bodies, id, static body => body.EntityId) is not null
                    ? TimberbornOwnedBodyPresence.Live : observeOther(id));
    }

    internal TimberbornOwnedBodyPresence PresenceAt(int index, Guid id) =>
        _ids[index] == id ? _presence[index] :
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
        for (int i = 0; i < _presence.Length; i++)
            if (readPresence(_ids[i]) != _presence[i])
                throw new InvalidOperationException("Historical native presence changed during material planning.");
    }

    // The history supplied to a read predates any births in that read. On reuse compare
    // the freshly observed presence with the committed history, never the old input keys.
    // Both lists are unique and sorted. Only a membership rebuild may admit or retire bodies.
    internal void RequireSameMembership(TimberbornOwnedConsequenceSnapshot history)
    {
        if (FindMembershipChanges(history).Changed)
            throw new NotSupportedException("Reusing a material layout requires unchanged native membership.");
    }

    internal readonly record struct Retirement(int OwnerIndex, int DamageIndex, string TargetKey);

    internal sealed record MembershipChanges(IReadOnlyList<int> Arrivals, IReadOnlyList<Retirement> Retirements)
    {
        internal static readonly MembershipChanges None = new(Array.Empty<int>(), Array.Empty<Retirement>());
        internal bool Changed => Arrivals.Count != 0 || Retirements.Count != 0;
    }

    // Stock and harvest can force a new material plan with the same owners.
    // Reuse only a confirmed absence of changes. Eligibility is always live.
    internal MembershipChanges FindMembershipChanges(TimberbornOwnedConsequenceSnapshot history)
    {
#if !WILDFIRE_VERIFY_PROJECTION
        if (_plan is not null && ReferenceEquals(_plan.VerifiedHistory, history)) return MembershipChanges.None;
#endif
        List<Retirement>? retirements = null;
        var owners = history.OwnerRows;
        if (_presence.Length != owners.Length)
            throw new ArgumentException("Every historical owner requires current native presence evidence.");
        // A verified read already aligned these declarations. Independent
        // readers supply their own presence evidence and need a fresh merge.
        var positions = _plan?.Positions ?? BodyPositions.Compare(_ids, Current.InventoryDeclarations);
        int nextMissing = 0, damageIndex = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            var owner = owners[i];
            var presence = PresenceAt(i, owner.EntityId);
            bool missing = nextMissing < positions.Missing.Length && positions.Missing[nextMissing] == i;
            if (missing) nextMissing++;
            bool retained = owner.Retention == OwnedBodyRetention.RetainedBody;
            if (!retained && presence != TimberbornOwnedBodyPresence.Absent)
                throw new NotSupportedException("A retired native identity cannot reappear.");
            if (presence != (missing ? TimberbornOwnedBodyPresence.Absent : TimberbornOwnedBodyPresence.Live))
                throw new NotSupportedException("Native owner is neither completely observed nor confirmed absent; lifecycle admission is incomplete.");
            if (missing && retained) (retirements ??= new()).Add(new(i, damageIndex, owner.TargetKey.StableId));
            // A historical owner keeps its identity after removal, but only
            // owners live at the previous step have a damage record.
            if (retained) damageIndex++;
        }
        if (positions.Arrivals.Count != 0 || retirements is not null)
            return new(positions.Arrivals, retirements ?? MembershipChanges.None.Retirements);

        if (_plan is not null) _plan.VerifiedHistory = history;
        return MembershipChanges.None;
    }

    internal bool SameReadings(TimberbornOwnedLifecycleObservation other) => Current.SameReadings(other.Current) && SamePresence(other);
    private bool SamePresence(TimberbornOwnedLifecycleObservation other)
    {
        if (_presence.Length != other._presence.Length) return false;
        for (int i = 0; i < _presence.Length; i++)
            if (_ids[i] != other._ids[i] || _presence[i] != other._presence[i])
                return false;
        return true;
    }
}
