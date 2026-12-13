namespace Wildfire.Timberborn.Ash;

/// <summary>Transient per-worker retry delay. A blocked route from one flag need not block another.</summary>
internal sealed class AshRouteFailures
{
    private const long RetryDelay = 60;
    private readonly Dictionary<int, long> _failures = new();

    public bool Deferred(int cell, long revision) =>
        _failures.TryGetValue(cell, out long failed) && revision - failed is >= 0 and <= RetryDelay;

    public void Record(int cell, long revision)
    {
        // Prune even if an old target disappeared entirely after rain or collection.
        foreach (int expired in _failures.Keys.Where(key => !Deferred(key, revision)).ToArray())
            _failures.Remove(expired);
        _failures[cell] = revision;
    }
}
