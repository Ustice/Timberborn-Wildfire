using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// One offer. Check the two walks the volunteer will actually make.
// Keep the original order of complete trips and search for another
// throw from a single reachable pickup point.
internal sealed class VolunteerRoutes
{
    private const int BlockedPreviewLimit = 4;

    internal BlockedApproach? Obstruction { get; private set; }

    internal IEnumerable<(T Input, Vector3 Pickup, Vector3 Approach)> Plan<T>(
        FireSafetyField field, Vector3 origin, VolunteerAim target,
        IEnumerable<(T Input, Vector3 Pickup)> banks)
    {
        Obstruction = target.Obstruction;
        (T Input, Vector3 Pickup)? blocked = null;
        double? Delivery((T Input, Vector3 Pickup) bank)
        {
            var distance = field.ThrowingDistance(bank.Pickup, target.Approach, out var hit);
            if (hit.HasValue && (blocked is null || (bank.Pickup - target.Center).sqrMagnitude <
                (blocked.Value.Pickup - target.Center).sqrMagnitude))
            {
                blocked = bank;
                Obstruction = new(target.CellIndex, hit.Value.Center);
            }
            return distance;
        }

        // With no clear preview, bound the extra work at a long waterfront.
        // The ranker measures each footing once, in lower-bound order.
        int checks = 0;
        double? Fetch(Vector3 shore) => target.Obstruction.HasValue && ++checks > BlockedPreviewLimit
            ? null : field.SafeDistance(origin, shore);

        foreach (var bank in Rank(banks, origin, target.Approach, target.Center, Fetch, Delivery))
        {
            Obstruction = null;
            yield return (bank.Input, bank.Pickup, target.Approach);
        }

        if (blocked is { } fallback &&
            AlternateStop(field, origin, fallback.Pickup, target.Center, target.Approach) is { } stop)
        {
            Obstruction = null;
            yield return (fallback.Input, fallback.Pickup, stop);
        }
    }

    internal static IEnumerable<(T Input, Vector3 Pickup)> Rank<T>(
        IEnumerable<(T Input, Vector3 Pickup)> candidates, Vector3 origin, Vector3 approach,
        Vector3 fire, Func<Vector3, double?> fetchDistance, Func<(T Input, Vector3 Pickup), double?> deliveryDistance)
    {
        var start = FireSafetyField.Point(origin);
        var end = FireSafetyField.Point(approach);
        // Volunteer equipment leaves native speed unchanged. Dry land can
        // border more than one intake, so check a given footing only once.
        var distances = new Dictionary<Vector3, double?>();
        bool InThrowRange(Vector3 shore) => WardenTargetSelector.InReach(fire, shore);
        double? Measure((T Input, Vector3 Pickup) candidate)
        {
            var shore = candidate.Pickup;
            if (distances.TryGetValue(shore, out var cached)) return cached;
            var fetch = fetchDistance(shore);
            // Keep a safe fallback walk in case the worker stops short or the
            // target changes. A throw from the bank needs no second walk.
            double? length = null;
            if (fetch.HasValue && deliveryDistance(candidate) is { } walk)
                length = fetch.Value + (InThrowRange(shore) ? 0 : walk);
            distances.Add(shore, length);
            return length;
        }
        return WaterPickupSearch.ByDistance(candidates,
            candidate =>
            {
                var shore = FireSafetyField.Point(candidate.Pickup);
                return start.DistanceTo(shore) + (InThrowRange(candidate.Pickup) ? 0 : shore.DistanceTo(end));
            },
            Measure);
    }

    internal static Vector3? AlternateStop(FireSafetyField field, Vector3 origin, Vector3 current,
        Vector3 center, Vector3 previous)
    {
        const float range = FireBellStation.ResponseRange;
        double shortest = double.PositiveInfinity;
        Vector3? best = null;
        foreach (var candidate in WardenTargetSelector.WorkingPositions(center))
        {
            if (candidate.Equals(previous) || (candidate - origin).sqrMagnitude > range * range ||
                (candidate - current).sqrMagnitude >= shortest * shortest) continue;
            if (field.ThrowingDistance(current, candidate, out _) is not double distance || distance >= shortest) continue;
            best = candidate;
            shortest = distance;
        }
        return best;
    }
}
