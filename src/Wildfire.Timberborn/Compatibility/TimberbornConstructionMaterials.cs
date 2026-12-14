using Timberborn.Buildings;

namespace Wildfire.Timberborn.Compatibility;

internal static class TimberbornConstructionMaterials
{
    // Captured costs have unique, ordinally sorted IDs. Check the usual zero- or
    // one-good definition without a LINQ sort and retain normalization for other orders.
    internal static bool Matches(BuildingSpec spec, IReadOnlyList<TimberbornBurnDamageResourceStack> expected)
    {
        RequireSettled(spec);
        var costs = spec.BuildingCost;
        if (costs.Length != expected.Count) return false;
        for (int i = 0; i < costs.Length; i++)
        {
            var cost = new TimberbornBurnDamageResourceStack(costs[i].Id, costs[i].Amount);
            if (cost.ResourceId != expected[i].ResourceId) return expected.SequenceEqual(Read(spec));
            if (cost.Amount != expected[i].Amount) return false;
        }
        return true;
    }

    internal static IReadOnlyList<TimberbornBurnDamageResourceStack> Read(BuildingSpec spec)
    {
        RequireSettled(spec);
        return spec.BuildingCost.Select(cost => new TimberbornBurnDamageResourceStack(cost.Id, cost.Amount))
            .OrderBy(cost => cost.ResourceId, StringComparer.Ordinal).ToArray();
    }

    private static void RequireSettled(BuildingSpec spec)
    {
        if (spec is null || spec.BuildingCost.IsDefault)
            throw new InvalidOperationException("Native building has no settled construction definition.");
    }
}
