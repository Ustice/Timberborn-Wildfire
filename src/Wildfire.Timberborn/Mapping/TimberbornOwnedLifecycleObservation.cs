namespace Wildfire.Timberborn.Mapping;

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
    internal bool SameMaterialReadings(TimberbornOwnedLifecycleObservation other) => Current.SameMaterialReadings(other.Current) && SamePresence(other);
    private bool SamePresence(TimberbornOwnedLifecycleObservation other) =>
        HistoricalPresence.Count == other.HistoricalPresence.Count && HistoricalPresence.All(pair =>
            other.HistoricalPresence.TryGetValue(pair.Key, out var presence) && pair.Value == presence);
}
