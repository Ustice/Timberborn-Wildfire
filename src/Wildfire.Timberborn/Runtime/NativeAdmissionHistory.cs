namespace Wildfire.Timberborn.Runtime;

// Only intakes and tree remnants consult prior ownership during admission.
// An unrelated new owner cannot change their classification. The lifecycle
// still observes every current and historical entity on every dispatch.
internal sealed class NativeAdmissionHistory
{
    private readonly List<(Guid Id, bool Owned)> _checks = new();
    private IReadOnlyList<Guid>? _published;
    private Predicate<Guid> _lookup;

    internal NativeAdmissionHistory(IReadOnlyList<Guid> ids)
    {
        // Independent restore callers can change an array in place. Only
        // the immutable order published by the association proves identity.
        if (OwnedHistoryAssociation.IsPublishedOrder(ids)) _published = ids;
        _lookup = OwnedHistoryAssociation.OwnerLookup(ids);
    }

    internal bool WasOwned(Guid id)
    {
        bool owned = _lookup(id);
        _checks.Add((id, owned));
        return owned;
    }

    internal bool Matches(IReadOnlyList<Guid> ids)
    {
        if (ReferenceEquals(_published, ids)) return true;
        var lookup = OwnedHistoryAssociation.OwnerLookup(ids);
        foreach (var check in _checks)
            if (lookup(check.Id) != check.Owned) return false;
        // A standing tree can consult its ownership for the first time on
        // this walk, even if no earlier admission needed a history check.
        _published = OwnedHistoryAssociation.IsPublishedOrder(ids) ? ids : null;
        _lookup = lookup;
        return true;
    }
}
