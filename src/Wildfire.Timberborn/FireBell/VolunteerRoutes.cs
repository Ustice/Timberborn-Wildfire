using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// Check the two walks the volunteer will actually make.
// Keep the original order of complete trips and search for another
// throw from a single reachable pickup point.
internal sealed class VolunteerRoutes
{
    private const int BlockedPreviewLimit = 4;

    // Resume only the search order. Every survey reads current sources
    // and checks both walks again. A pause must not advance the window.
    private (int Cell, Vector3 Origin, Vector3 Stop)? _search;
    private long _revision;
    private int _start, _next;

    private Preview? BeginPreview(VolunteerAim target, Vector3 origin, long revision)
    {
        if (!target.Obstruction.HasValue) return null;
        var search = (target.CellIndex, origin, target.Approach);
        if (_search != search)
        {
            _search = search;
            _start = _next = 0;
        }
        else if (revision != _revision) _start = _next;
        _revision = revision;
        return new Preview(_start);
    }

    internal sealed class Preview
    {
        private readonly int _start;
        internal Preview(int start) => _start = start;
        private int _visited;
        internal int Next { get; private set; }

        internal bool Skip() => _visited++ < _start;

        internal bool Full(int measured)
        {
            if (measured < BlockedPreviewLimit) return false;
            // Count inputs in travel order, including duplicates and unusable
            // columns. Only distinct usable footings consume walking checks.
            if (Next == 0) Next = _visited - 1;
            return true;
        }
    }

    internal BlockedApproach? Obstruction { get; private set; }

    internal IEnumerable<(T Input, Vector3 Pickup, Vector3 Approach)> Plan<T>(
        FireSafetyField field, Vector3 origin, VolunteerAim target,
        IEnumerable<(T Input, Vector3 Pickup)> banks, Func<T, Vector3, bool>? canUse = null)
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

        // If smoke blocked the initial preview, limit the extra pathfinding
        // to four distinct footings that actually have a usable supply.
        var preview = BeginPreview(target, origin, field.Revision);
        foreach (var bank in Rank(banks, origin, target.Approach, target.Center,
            shore => field.SafeDistance(origin, shore), Delivery, canUse, preview))
        {
            Obstruction = null;
            _next = _start;
            yield return (bank.Input, bank.Pickup, target.Approach);
        }

        if (blocked is { } fallback &&
            AlternateStop(field, origin, fallback.Pickup, target.Center, target.Approach) is { } stop)
        {
            Obstruction = null;
            _next = _start;
            yield return (fallback.Input, fallback.Pickup, stop);
        }
        _next = preview?.Next ?? 0;
    }

    internal static IEnumerable<(T Input, Vector3 Pickup)> Rank<T>(
        IEnumerable<(T Input, Vector3 Pickup)> candidates, Vector3 origin, Vector3 approach,
        Vector3 fire, Func<Vector3, double?> fetchDistance, Func<(T Input, Vector3 Pickup), double?> deliveryDistance,
        Func<T, Vector3, bool>? canUse = null, Preview? preview = null)
    {
        var start = FireSafetyField.Point(origin);
        var end = FireSafetyField.Point(approach);
        // Volunteer equipment leaves native speed unchanged. Dry land can
        // border more than one intake, so check a given footing only once.
        var distances = new Dictionary<Vector3, double?>();
        bool InThrowRange(Vector3 shore) => WardenTargetSelector.InReach(fire, shore);
        double? Measure((T Input, Vector3 Pickup) candidate)
        {
            if (preview?.Skip() == true) return null;
            var shore = candidate.Pickup;
            bool measured = distances.TryGetValue(shore, out var cached);
            if (measured && !cached.HasValue) return null;
            if (!measured && preview?.Full(distances.Count) == true) return null;
            // A path belongs to a footing. Permission to draw water belongs
            // to the individual column, even when two share that path.
            // Tank offers have already checked the inventory at each door.
            if (canUse is not null && !canUse(candidate.Input, shore)) return null;
            if (measured) return cached;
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
