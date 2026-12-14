namespace Wildfire.Timberborn.Runtime;

// Only intakes and tree remnants consult prior ownership during admission.
// An unrelated new owner cannot change their classification. The lifecycle
// still observes every current and historical entity on every dispatch.
internal sealed class NativeAdmissionHistory
{
    private readonly List<(Guid Id, bool Owned)> _checks = new();

    internal bool WasOwned(Guid id, HashSet<Guid> owners)
    {
        bool owned = owners.Contains(id);
        _checks.Add((id, owned));
        return owned;
    }

    internal bool Matches(HashSet<Guid> owners)
    {
        foreach (var check in _checks)
            if (owners.Contains(check.Id) != check.Owned) return false;
        return true;
    }
}
