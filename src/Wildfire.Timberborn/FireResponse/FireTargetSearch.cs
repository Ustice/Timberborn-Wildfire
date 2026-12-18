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
        IOrderedEnumerable<(int Index, Vector3 Position)> nearby, Vector3 start, Vector3 station, long revision)
    {
        var route = (start, station);
        if (_route != route) _after = null;
        else if (_revision != revision) _after = _next;
        _route = route;
        _revision = revision;
        _next = null;

        // Nearby orders equal distances by ascending cell index. A direct
        // success stops enumeration, so the next survey starts nearby again.
        int count = 0;
        (float, int) last = default;
        foreach (var fire in nearby)
        {
            var key = ((fire.Position - start).sqrMagnitude, fire.Index);
            if (_after is { } boundary && key.CompareTo(boundary) <= 0) continue;
            if (count == Limit)
            {
                _next = last;
                yield break;
            }
            count++;
            last = key;
            yield return fire;
        }

        // If the whole far edge went out, spend the unused budget nearby.
        if (count != 0 || !_after.HasValue) yield break;
        _after = null;
        foreach (var fire in nearby.Take(Limit)) yield return fire;
    }
}
