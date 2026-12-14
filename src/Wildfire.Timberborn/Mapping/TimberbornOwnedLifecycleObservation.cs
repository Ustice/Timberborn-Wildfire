namespace Wildfire.Timberborn.Mapping;

// First failed reuse check, not a count of all simultaneous changes.
internal enum MaterialLayoutChange
{
    None, FirstRead, Session, Membership, Placement, Yield, YieldAvailability, YieldAmount,
    Inventory, StockContents, Exclusion, Sources,
    Environment, Retained, Lifecycle, Harvest
}

// Valid only when the complete comparison succeeds. Otherwise the caller
// discards this list and builds the entire world from the current observation.
internal sealed class MaterialLayoutUpdates
{
    internal List<TimberbornInitialMaterialBody> StockChanges { get; } = new();
    internal int Plants { get; private set; }
    internal int Buildings => StockChanges.Count - Plants;

    internal void RefreshStock(TimberbornInitialMaterialBody body)
    {
        StockChanges.Add(body);
        if (body.Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop) Plants++;
    }

    internal bool RefreshBaseline { get; set; }
    internal bool Any => RefreshBaseline || StockChanges.Count != 0;
}

/// <summary>Complete current world plus exact registry presence for every historical owner.</summary>
internal sealed class TimberbornOwnedLifecycleObservation
{
    internal TimberbornOwnedLifecycleObservation(TimberbornOwnedRestoreObservation current,
        IEnumerable<KeyValuePair<Guid, TimberbornOwnedBodyPresence>> historicalPresence)
    {
        Current = current ?? throw new ArgumentNullException(nameof(current));
        var presence = new Dictionary<Guid, TimberbornOwnedBodyPresence>();
        foreach (var pair in historicalPresence)
            if (pair.Key == Guid.Empty ||
                pair.Value is < TimberbornOwnedBodyPresence.Absent or > TimberbornOwnedBodyPresence.InvalidNativeReference ||
                !presence.TryAdd(pair.Key, pair.Value))
                throw new ArgumentException("Historical native presence requires unique exact identities and valid states.");
        HistoricalPresence = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, TimberbornOwnedBodyPresence>(presence);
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

    // The history supplied to a read predates any births in that read. On reuse compare
    // the freshly observed presence with the committed history, never the old input keys.
    // Both lists are unique and sorted. Only a membership rebuild may admit or retire bodies.
    // Return true when every retained identity matches and there are no additions.
    internal bool ValidateMembership(TimberbornOwnedConsequenceSnapshot history, bool allowMembershipChanges)
    {
        if (HistoricalPresence.Count != history.Owners.Count)
            throw new ArgumentException("Every historical owner requires current native presence evidence.");
        var bodies = Current.RetainedBodies;
        int index = 0, matched = 0;
        bool retired = false;
        foreach (var owner in history.Owners)
        {
            if (!HistoricalPresence.TryGetValue(owner.EntityId, out var presence))
                throw new ArgumentException("Every historical owner requires current native presence evidence.");
            while (allowMembershipChanges && index < bodies.Count && bodies[index].EntityId.CompareTo(owner.EntityId) < 0)
                index++;
            bool observed = index < bodies.Count && bodies[index].EntityId == owner.EntityId;
            bool retained = owner.Retention == OwnedBodyRetention.RetainedBody;
            if (!retained && presence != TimberbornOwnedBodyPresence.Absent)
                throw new NotSupportedException("A retired native identity cannot reappear.");
            if (presence != (observed ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent))
                throw new NotSupportedException("Native owner is neither completely observed nor confirmed absent; lifecycle admission is incomplete.");
            if (!allowMembershipChanges && retained != observed)
                throw new NotSupportedException("Reusing a material layout requires unchanged native membership.");
            if (observed)
            {
                index++;
                matched++;
            }
            else if (retained) retired = true;
        }
        if (!allowMembershipChanges && index != bodies.Count)
            throw new NotSupportedException("Reusing a material layout cannot admit new bodies.");
        // Count identities matched, not just total bodies. An arrival and a
        // retirement can occur in the same native tick.
        return !retired && matched == bodies.Count;
    }

    internal bool SameReadings(TimberbornOwnedLifecycleObservation other) => Current.SameReadings(other.Current) && SamePresence(other);
    private bool SamePresence(TimberbornOwnedLifecycleObservation other) =>
        HistoricalPresence.Count == other.HistoricalPresence.Count && HistoricalPresence.All(pair =>
            other.HistoricalPresence.TryGetValue(pair.Key, out var presence) && pair.Value == presence);
}
