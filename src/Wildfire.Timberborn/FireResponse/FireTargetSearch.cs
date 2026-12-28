using UnityEngine;

namespace Wildfire.Timberborn.FireResponse;

// One responder's initial search at one station. A large unreachable
// cluster shouldn't hide a reachable edge forever. Keep only a distance
// and a tie breaker, so burned-out cells can disappear between surveys.
internal sealed class FireTargetSearch
{
    internal const int Limit = 32;
    internal (Vector3 Origin, int Reach)? HorizontalLimit { get; init; }

    private (Vector3 Start, Vector3 Station) _route;
    private long _revision;
    private (float Distance, int Cell)? _after, _next;

    internal IEnumerable<(int Index, Vector3 Position)> Survey(
        List<(int Index, Vector3 Position)> fires, Vector3 start, Vector3 station, long revision, int range)
    {
        var route = (start, station);
        if (_route != route) _after = null;
        else if (_revision != revision) _after = _next;
        _route = route;
        _revision = revision;
        _next = null;

        var nearest = new Candidate[Math.Min(Limit, fires.Count)];
        int count = Collect(fires, start, station, range, nearest);
        if (count == 0 && _after.HasValue)
        {
            // The far edge burned out. Use this survey for the nearest flames.
            _after = null;
            // Keep the full count so exhausting this group advances the next survey.
            count = Collect(fires, start, station, range, nearest);
        }

        for (int i = 0; i < Math.Min(count, Limit); i++)
            yield return (nearest[i].Key.Cell, nearest[i].Position);

        // Only an exhausted search moves on. Finding a route, even at the
        // last stop, leaves the next survey free to start nearby again.
        if (count > Limit) _next = nearest[Limit - 1].Key;
    }

    private readonly record struct Candidate((float Distance, int Cell) Key, Vector3 Position);

    // Count every eligible flame, but keep only the nearest group in order.
    // The field arrives in ascending cell order, so equal distances stay put.
    private int Collect(List<(int Index, Vector3 Position)> fires, Vector3 start, Vector3 station, int range,
        Candidate[] nearest)
    {
        int count = 0;
        foreach (var fire in fires)
        {
            float radiusSquared = (fire.Position - station).sqrMagnitude;
            if (!float.IsFinite(radiusSquared) || radiusSquared > range * range) continue;
            // A redirect has only one group. A fire near the bank can be too
            // far from work for any stop, even throwing from the boundary.
            // Do not limit the drop from a high path to a lower flame.
            if (HorizontalLimit is { } duty)
            {
                var delta = fire.Position - duty.Origin;
                if (delta.x * delta.x + delta.z * delta.z > duty.Reach * duty.Reach) continue;
            }
            var key = ((fire.Position - start).sqrMagnitude, fire.Index);
            if (_after is { } boundary && key.CompareTo(boundary) <= 0) continue;
            Insert(nearest, count, new(key, fire.Position));
            count++;
        }
        return count;
    }

    private static void Insert(Candidate[] nearest, int count, Candidate fire)
    {
        // When the group is full, only a closer fire can displace its last member.
        int last = Math.Min(count, Limit - 1);
        float distance = fire.Key.Distance;
        if (count >= Limit && distance.CompareTo(nearest[last].Key.Distance) >= 0) return;
        int slot = last;
        while (slot > 0 && distance.CompareTo(nearest[slot - 1].Key.Distance) < 0) slot--;
        if (slot < last) Array.Copy(nearest, slot, nearest, slot + 1, last - slot);
        nearest[slot] = fire;
    }
}
