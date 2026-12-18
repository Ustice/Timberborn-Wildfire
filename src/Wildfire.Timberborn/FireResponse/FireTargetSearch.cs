using UnityEngine;

namespace Wildfire.Timberborn.FireResponse;

// One responder's initial search at one station. A large unreachable
// cluster shouldn't hide a reachable edge forever. Keep only a distance
// and a tie breaker, so burned-out cells can disappear between surveys.
internal sealed class FireTargetSearch
{
    internal const int Limit = 32;
    private (Vector3 Start, Vector3 Station) _route;
    private long _revision;
    private (float Distance, int Cell)? _after, _next;

    internal IEnumerable<(int Index, Vector3 Position)> Survey(
        IEnumerable<(int Index, Vector3 Position)> fires, Vector3 start, Vector3 station, long revision)
    {
        var route = (start, station);
        if (_route != route) _after = null;
        else if (_revision != revision) _after = _next;
        _route = route;
        _revision = revision;
        _next = null;

        // The field scan already puts ties in ascending cell order.
        // Filter before sorting so only the next 32 plus one lookahead
        // need ordering. Never build paths for the lookahead.
        float Distance((int Index, Vector3 Position) fire) => (fire.Position - start).sqrMagnitude;
        var candidates = _after is { } boundary
            ? fires.Where(fire => (Distance(fire), fire.Index).CompareTo(boundary) > 0)
            : fires;
        int count = 0;
        (float, int) last = default;
        foreach (var fire in candidates.OrderBy(Distance).Take(Limit + 1))
        {
            if (count == Limit)
            {
                _next = last;
                yield break;
            }
            count++;
            last = (Distance(fire), fire.Index);
            yield return fire;
        }

        // If the whole far edge went out, spend the unused budget nearby.
        if (count != 0 || !_after.HasValue) yield break;
        _after = null;
        foreach (var fire in fires.OrderBy(Distance).Take(Limit)) yield return fire;
    }
}
