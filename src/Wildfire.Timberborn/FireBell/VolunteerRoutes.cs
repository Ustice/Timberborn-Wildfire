using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// One offer. Check the two walks the volunteer will actually make.
// Keep the original order of complete trips and search for another
// throw only from one reachable bank, never once per water column.
internal sealed class VolunteerRoutes
{
    private const int BlockedPreviewBankLimit = 4;

    internal BlockedApproach? Obstruction { get; private set; }

    internal IEnumerable<(Vector3Int Input, Vector3 Shore, Vector3 Approach)> Plan(
        FireSafetyField field, Vector3 origin, VolunteerAim target,
        IEnumerable<(Vector3Int Input, Vector3 Shore)> banks)
    {
        Obstruction = target.Obstruction;
        (Vector3Int Input, Vector3 Shore)? blocked = null;
        double? Delivery((Vector3Int Input, Vector3 Shore) bank)
        {
            var distance = field.ThrowingDistance(bank.Shore, target.Approach, out var hit);
            if (hit.HasValue && (blocked is null || (bank.Shore - target.Center).sqrMagnitude <
                (blocked.Value.Shore - target.Center).sqrMagnitude))
            {
                blocked = bank;
                Obstruction = new(target.CellIndex, hit.Value.Center);
            }
            return distance;
        }

        // With no clear preview, bound the extra work at a long waterfront.
        // The ranker measures each footing once, in lower-bound order.
        int checks = 0;
        double? Fetch(Vector3 shore) => target.Obstruction.HasValue && ++checks > BlockedPreviewBankLimit
            ? null : field.SafeDistance(origin, shore);

        foreach (var bank in Rank(banks, origin, target.Approach, target.Center, Fetch, Delivery))
        {
            Obstruction = null;
            yield return (bank.Input, bank.Shore, target.Approach);
        }

        if (blocked is { } fallback &&
            AlternateStop(field, origin, fallback.Shore, target.Center, target.Approach) is { } stop)
        {
            Obstruction = null;
            yield return (fallback.Input, fallback.Shore, stop);
        }
    }

    internal static IEnumerable<(Vector3Int Input, Vector3 Shore)> Rank(
        IEnumerable<(Vector3Int Input, Vector3 Shore)> candidates, Vector3 origin, Vector3 approach,
        Vector3 fire, Func<Vector3, double?> fetchDistance, Func<(Vector3Int Input, Vector3 Shore), double?> deliveryDistance)
    {
        var start = FireSafetyField.Point(origin);
        var end = FireSafetyField.Point(approach);
        // Volunteer equipment leaves native speed unchanged. Dry land can
        // border more than one intake, so check a given footing only once.
        var distances = new Dictionary<Vector3, double?>();
        bool FromBank(Vector3 shore) => WardenTargetSelector.InReach(fire, shore);
        double? Measure((Vector3Int Input, Vector3 Shore) candidate)
        {
            var shore = candidate.Shore;
            if (distances.TryGetValue(shore, out var cached)) return cached;
            var fetch = fetchDistance(shore);
            // Keep a safe fallback walk in case the worker stops short or the
            // target changes. A throw from the bank needs no second walk.
            double? length = null;
            if (fetch.HasValue && deliveryDistance(candidate) is { } walk)
                length = fetch.Value + (FromBank(shore) ? 0 : walk);
            distances.Add(shore, length);
            return length;
        }
        return WaterPickupSearch.ByDistance(candidates,
            candidate =>
            {
                var shore = FireSafetyField.Point(candidate.Shore);
                return start.DistanceTo(shore) + (FromBank(candidate.Shore) ? 0 : shore.DistanceTo(end));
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
