namespace Wildfire.Timberborn.Mapping;

// First failed reuse check, not a count of all simultaneous changes.
internal enum MaterialLayoutChange
{
    None, FirstRead, Session, Membership, Placement, Yield, YieldAvailability, YieldAmount,
    Inventory, BuildingContents, Exclusion, Sources,
    Environment, Retained, Lifecycle, Presence, Harvest
}

// Valid only when the complete comparison succeeds. Otherwise the caller
// discards this list and builds the entire world from the current observation.
internal sealed class MaterialLayoutUpdates
{
    internal List<TimberbornInitialMaterialBody> Buildings { get; } = new();
    internal bool RefreshBaseline { get; set; }
    internal bool Any => RefreshBaseline || Buildings.Count != 0;
}

/// <summary>Complete current world plus exact registry presence for every historical owner.</summary>
internal sealed class TimberbornOwnedLifecycleObservation
{
    internal TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        IEnumerable<KeyValuePair<Guid, TimberbornOwnedBodyPresence>> historicalPresence)
    {
        Current = current ?? throw new ArgumentNullException(nameof(current));
        var presence = historicalPresence.ToArray();
        if (presence.Any(item => item.Key == Guid.Empty || !Enum.IsDefined(typeof(TimberbornOwnedBodyPresence), item.Value)) ||
            presence.Select(item => item.Key).Distinct().Count() != presence.Length)
            throw new ArgumentException("Historical native presence requires unique exact identities and valid states.");
        HistoricalPresence = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, TimberbornOwnedBodyPresence>(presence.ToDictionary(item => item.Key, item => item.Value));
    }
    internal TimberbornOwnedRestoreObservation Current { get; }
    internal IReadOnlyDictionary<Guid, TimberbornOwnedBodyPresence> HistoricalPresence { get; }

    /// <summary>After exact native body, membership and environment revalidation in the same scope,
    /// reread the remaining lifecycle facts without rebuilding the complete world observation.</summary>
    internal void RequireLifecycleUnchanged(
        Func<TimberbornInitialMaterialBody, TimberbornBodyInventoryDeclarations, TimberbornRetainedBodyObservation> readState,
        Func<Guid, TimberbornOwnedBodyPresence> readPresence)
    {
        for (int index = 0; index < Current.RetainedBodies.Count; index++)
            if (!Current.States[index].SameReadings(readState(Current.RetainedBodies[index], Current.InventoryDeclarations.Bodies[index])))
                throw new InvalidOperationException("Native lifecycle state changed during material planning.");
        foreach (var pair in HistoricalPresence)
            if (readPresence(pair.Key) != pair.Value)
                throw new InvalidOperationException("Historical native presence changed during material planning.");
    }

    internal void RequireSupported(TimberbornOwnedConsequenceSnapshot history)
    {
        Current.RequireSupported(Current.RetainedBodies.Select(body => body.EntityId).ToArray());
        if (!HistoricalPresence.Keys.ToHashSet().SetEquals(history.Owners.Select(owner => owner.EntityId)))
            throw new ArgumentException("Every historical owner requires current native presence evidence.");
        var currentIds = Current.RetainedBodies.Select(body => body.EntityId).ToHashSet();
        foreach (var owner in history.Owners)
        {
            var presence = HistoricalPresence[owner.EntityId];
            if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner && presence != TimberbornOwnedBodyPresence.Absent)
                throw new NotSupportedException("A retired native identity cannot reappear.");
            if (presence is not (TimberbornOwnedBodyPresence.Live or TimberbornOwnedBodyPresence.Absent) ||
                currentIds.Contains(owner.EntityId) != (presence == TimberbornOwnedBodyPresence.Live))
                throw new NotSupportedException("Native owner is neither completely observed nor confirmed absent; lifecycle admission is incomplete.");
        }
    }

    internal bool SameReadings(TimberbornOwnedLifecycleObservation other) => Current.SameReadings(other.Current) && SamePresence(other);
    internal MaterialLayoutChange CompareLayout(TimberbornOwnedLifecycleObservation other, MaterialLayoutUpdates updates)
    {
        var change = Current.CompareLayout(other.Current, updates);
        if (change != MaterialLayoutChange.None) return change;
        return SamePresence(other) ? MaterialLayoutChange.None : MaterialLayoutChange.Presence;
    }
    private bool SamePresence(TimberbornOwnedLifecycleObservation other) =>
        HistoricalPresence.Count == other.HistoricalPresence.Count && HistoricalPresence.All(pair =>
            other.HistoricalPresence.TryGetValue(pair.Key, out var presence) && pair.Value == presence);
}
