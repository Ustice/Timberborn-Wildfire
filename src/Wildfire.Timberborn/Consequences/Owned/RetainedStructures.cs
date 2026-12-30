namespace Wildfire.Timberborn.Consequences;

// One index per immutable owner list. Target IDs are permanent within
// its registry. Local material refreshes must keep those same bindings.
// Registration and retirement drop the index with the owner list.
internal sealed class RetainedStructures
{
    private readonly Entry[] _entries;
    private TimberbornBurnDamageService.DamageRevision? _revision;

    private struct Entry
    {
        internal readonly OwnedConsequenceOwner Owner;
        internal readonly uint Target;
        internal bool Damaged;

        internal Entry(OwnedConsequenceOwner owner, uint target) => (Owner, Target, Damaged) = (owner, target, false);
    }

    internal RetainedStructures(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornNativeMaterialRegistry registry)
    {
        // Count on rebuild so a forest does not reserve a slot per tree.
        // Both passes read the same immutable history in Guid order.
        if (!PublishedRows<OwnedConsequenceOwner>.TryRead(owners, out var rows))
            rows = owners.ToArray();
        int count = 0;
        foreach (var owner in rows)
            if (Included(owner)) count++;
        _entries = new Entry[count];
        int index = 0;
        foreach (var owner in rows)
            if (Included(owner)) _entries[index++] = new(owner, registry.TargetIdFor(owner.EntityId));

        static bool Included(OwnedConsequenceOwner owner) => owner.Retention == OwnedBodyRetention.RetainedBody &&
            owner.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile;
    }

    // Presence was checked for every owner. Reuse only the damage bit.
    // A hot target can move or cool independently of any damage write.
    internal void Capture(TimberbornBurnDamageService damage, HashSet<uint> dangerous,
        List<TimberbornOwnedStructureClosure> result)
    {
        var revision = damage.CurrentDamageRevision;
        bool refresh = !ReferenceEquals(_revision, revision);
        // A failed lookup must invalidate even the previous revision.
        // An earlier slot may already contain the new damage bit.
        if (refresh) _revision = null;
        foreach (ref var entry in _entries.AsSpan())
        {
            if (refresh)
            {
                if (!damage.TryGetState(entry.Owner.TargetKey, out var state))
                    throw new InvalidOperationException("Retained structure lost its canonical damage state.");
                entry.Damaged = state.DamageTaken > 0;
            }
            result.Add(new(entry.Owner.EntityId, entry.Damaged, dangerous.Contains(entry.Target)));
        }
        _revision = revision;
    }
}
