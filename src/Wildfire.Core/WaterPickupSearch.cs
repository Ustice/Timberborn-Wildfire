namespace Wildfire.Core;

// A natural intake is created in the game world only after selecting a path.
// Yield in travel order so a rejected intake can fall back to the next one.
public static class WaterPickupSearch
{
    // A tank is an emergency supply. Other reservations count against
    // the available half, and an odd unit stays with the settlement.
    public static bool HasSpareBucket(int capacity, int unreserved, int ahead = 0) =>
        capacity > 0 && ahead >= 0 && unreserved <= capacity &&
        (long)unreserved - ahead > capacity - capacity / 2;

    // Route planning only. A later pickup still needs a complete, settled clean receipt.
    public static bool CanFill(float depth, float cleanCredit, float unit, int ahead = 0) =>
        float.IsFinite(unit) && unit > 0 && float.IsFinite(depth) && depth >= 0 &&
        float.IsFinite(cleanCredit) && cleanCredit >= 0 && ahead >= 0 &&
        (double)depth + cleanCredit >= (1d + ahead) * unit;

    public static IEnumerable<T> ByDistance<T>(IEnumerable<T> sources,
        Func<T, double> directDistance, Func<T, double?> safeWalkingDistance)
    {
        // The sum of the two straight legs bounds the actual route from below.
        // Stable source order breaks ties. Avoid pathfinding for distant shores
        // once an earlier route is proven and the caller accepts it.
        var points = sources.ToArray();
        var candidates = points.Select((source, index) => (index, bound: directDistance(source)))
            .OrderBy(entry => entry.bound);
        var ready = new SortedSet<(double Length, int Index)>();
        foreach (var entry in candidates)
        {
            while (ready.Count != 0 && ready.Min.CompareTo((entry.bound, entry.index)) <= 0)
            {
                var best = ready.Min;
                ready.Remove(best);
                yield return points[best.Index];
            }
            if (safeWalkingDistance(points[entry.index]) is double length && double.IsFinite(length) && length >= 0)
                ready.Add((length, entry.index));
        }
        foreach (var best in ready) yield return points[best.Index];
    }
}
