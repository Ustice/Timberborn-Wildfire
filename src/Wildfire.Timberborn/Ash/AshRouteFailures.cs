using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

/// <summary>One worker's transient search around a flag. Never a reservation.</summary>
internal sealed class AshRouteFailures
{
    private const long RetryDelay = 60;
    private readonly Dictionary<int, long> _failures = new();
    private (Vector3Int Flag, WildfireAshQuality Grade, bool AtFlag)? _search;
    private long _forgetBefore;
    private bool _secondAttempt;

    // A route refused across a fire on the way back from a meal says
    // nothing about reachability once the worker reaches the flag.
    public void SearchFrom(Vector3Int flag, WildfireAshQuality grade, bool atFlag)
    {
        // A restored outbound walk can fail before the first search.
        var previous = _search;
        _search = (flag, grade, atFlag);
        if (previous == null || previous == _search) return;
        _failures.Clear();
        _forgetBefore = 0;
        _secondAttempt = false;
    }

    private long LastFailure(int cell) =>
        _failures.TryGetValue(cell, out long failed) && failed >= _forgetBefore ? failed : -1;

    private static bool CoolingDown(long failed, long revision) =>
        failed >= 0 && revision - failed is >= 0 and <= RetryDelay;

    public bool Deferred(int cell, long revision) => CoolingDown(LastFailure(cell), revision);

    public void Record(int cell, long revision) => _failures[cell] = revision;

    // Give the worker one more tick for a nearby alternative. Even a whole
    // hillside of unreachable ash must leave time for ordinary gathering.
    public bool TryAlternative(int cell, long revision)
    {
        _secondAttempt = !_secondAttempt && Deferred(cell, revision);
        return _secondAttempt;
    }

    public void Arrived(long revision)
    {
        _secondAttempt = false;
        // Keep only recent cooldowns in effect. The keys are bounded by
        // this flag's radius and cleared on reassignment.
        _forgetBefore = revision - RetryDelay;
    }

    // A large search can outlive the cooldown of its first rejection.
    // Always try new sites before revisiting the oldest eligible failure.
    public bool Prefer(NearbyAsh site, NearbyAsh? best, long revision)
    {
        if (_failures.Count == 0) return site.NearerThan(best);
        long last = LastFailure(site.Index);
        if (CoolingDown(last, revision)) return false;
        if (best is not { } current) return true;
        long prior = LastFailure(current.Index);
        return last < prior || last == prior && site.NearerThan(current);
    }
}
