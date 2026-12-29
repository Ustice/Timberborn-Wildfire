namespace Wildfire.Timberborn.Persistence;

/// <summary>Immutable damage rows for one observed revision. A new revision
/// checks every key, amount and tick, even on the same service.</summary>
internal sealed class TimberbornDamageReadings
{
    // Independent snapshots may wrap a mutable array. Only this reader owns
    // the backing array and copies it before changing even a single row.
    private sealed class CapturedRows : PublishedRows<TimberbornBurnDamagePersistenceEntry>
    {
        internal CapturedRows(TimberbornBurnDamagePersistenceEntry[] rows) : base(rows) { }
    }

    internal static bool IsCaptured(TimberbornConsequencePersistenceSnapshot snapshot) =>
        snapshot.BurnDamageStates is CapturedRows;

    private TimberbornConsequencePersistenceSnapshot? _snapshot;
    private TimberbornBurnDamageService.DamageRevision? _revision;

    internal TimberbornConsequencePersistenceSnapshot Capture(TimberbornBurnDamageService damage,
        TimberbornConsequencePersistenceSnapshot? staged = null)
    {
        var revision = damage.CurrentDamageRevision;
        if (_snapshot is not null && ReferenceEquals(_revision, revision)) return _snapshot;

        // Membership has already shifted surviving owners into their new positions.
        // A hit can follow staging in the very same step. Check every value before
        // reusing the snapshot or any row in it.
        var candidate = staged is not null && IsCaptured(staged) ? staged : _snapshot;
        var rows = candidate?.BurnDamageStates is CapturedRows published ? published.Rows : default;
        var states = damage.States;
        var next = candidate is null || rows.Length != states.Count
            ? new TimberbornBurnDamagePersistenceEntry[states.Count] : null;
        int index = 0;
        foreach (var state in states.Values)
        {
            var old = index < rows.Length ? rows[index] : null;
            if (old is not null && old.TargetKey == state.TargetKey.StableId &&
                old.DamageTaken == state.DamageTaken && old.LastDamagedTick == state.LastDamagedTick)
            {
                if (next is not null) next[index] = old;
            }
            else
            {
                next ??= rows.ToArray();
                next[index] = new(state.TargetKey.StableId, state.DamageTaken, state.LastDamagedTick);
            }
            index++;
        }
        _snapshot = next is null ? candidate! : new(new CapturedRows(next));
        _revision = revision;
        return _snapshot;
    }

    internal static TimberbornConsequencePersistenceSnapshot ApplyMembership(
        TimberbornConsequencePersistenceSnapshot previousDamage, TimberbornBurnDamageService newDamage,
        TimberbornOwnedLifecycleObservation.MembershipChanges changes)
    {
        var prior = previousDamage.BurnDamageStates;
        var fresh = TimberbornWildfirePersistenceCodec.CaptureConsequences(newDamage).BurnDamageStates;
        if (fresh.Count != changes.Arrivals.Count)
            throw new ArgumentException("Each new native owner requires a damage record.");

        // Retirements name prior positions. Independent saves can supply a
        // different order, so require an exact key at every position we skip.
        var removed = changes.Retirements;
        if (removed.Any(r => r.DamageIndex >= prior.Count || prior[r.DamageIndex].TargetKey != r.TargetKey))
        {
            var retired = new HashSet<string>(removed.Select(r => r.TargetKey), StringComparer.Ordinal);
            var kept = prior.Where(entry => !retired.Contains(entry.TargetKey)).ToList();
            if (kept.Count != prior.Count - retired.Count)
                throw new ArgumentException("Each retiring native owner requires its damage record.");
            kept.AddRange(fresh);
            return new(kept.AsReadOnly());
        }

        var arrivals = changes.Arrivals;
        var rows = new TimberbornBurnDamagePersistenceEntry[prior.Count - removed.Count + fresh.Count];
        int old = 0, written = 0, added = 0;
        foreach (var retirement in removed)
        {
            CopyUntil(retirement.DamageIndex);
            old++;
        }
        CopyUntil(prior.Count);
        if (added != fresh.Count) throw new ArgumentException("Missing damage rows before a new native owner.");
        return new(new CapturedRows(rows));

        // Arrival positions refer to the finished table. Copy each unchanged
        // run once, stopping at either the next arrival or the next retirement.
        void CopyUntil(int end)
        {
            while (added < fresh.Count && arrivals[added] - written <= end - old)
            {
                Copy(arrivals[added] - written);
                rows[written++] = fresh[added++];
            }
            Copy(end - old);
        }

        void Copy(int count)
        {
            if (prior is CapturedRows captured)
                captured.Rows.Slice(old, count).CopyTo(rows.AsSpan(written));
            else
                for (int i = 0; i < count; i++) rows[written + i] = prior[old + i];
            old += count;
            written += count;
        }
    }
}
