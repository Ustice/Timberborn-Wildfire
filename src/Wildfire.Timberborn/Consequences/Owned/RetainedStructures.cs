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

    internal RetainedStructures(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornNativeMaterialRegistry registry) =>
        _entries = owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody &&
                owner.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile)
            .Select(owner => new Entry(owner, registry.TargetIdFor(owner.EntityId))).ToArray();

    // Presence was checked for every owner. Reuse only the damage bit.
    // A hot target can move or cool independently of any damage write.
    internal void Capture(TimberbornBurnDamageService damage, HashSet<uint> dangerous,
        List<TimberbornOwnedStructureClosure> result)
    {
        var revision = damage.CurrentDamageRevision;
        bool refresh = !ReferenceEquals(_revision, revision);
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
