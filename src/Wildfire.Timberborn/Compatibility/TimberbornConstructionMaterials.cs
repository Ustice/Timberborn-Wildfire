using Timberborn.Buildings;

namespace Wildfire.Timberborn.Compatibility;

internal static class TimberbornConstructionMaterials
{
    // The captured body requires unique goods. Finding every captured cost in
    // an equally long native list also rules out duplicate or missing goods.
    internal static bool Matches(BuildingSpec spec, IReadOnlyList<TimberbornBurnDamageResourceStack> captured)
    {
        if (spec is null || spec.BuildingCost.IsDefault)
            throw new InvalidOperationException("Native building has no settled construction definition.");
        var costs = spec.BuildingCost;
        if (costs.Length != captured.Count) return false;
        for (int i = 0; i < captured.Count; i++)
        {
            var expected = captured[i];
            int j = 0;
            while (j < costs.Length && costs[j].Id != expected.ResourceId) j++;
            if (j == costs.Length || costs[j].Amount != expected.Amount) return false;
        }
        return true;
    }

    internal static IReadOnlyList<TimberbornBurnDamageResourceStack> Read(BuildingSpec spec)
    {
        if (spec is null || spec.BuildingCost.IsDefault)
            throw new InvalidOperationException("Native building has no settled construction definition.");
        return spec.BuildingCost.Select(cost => new TimberbornBurnDamageResourceStack(cost.Id, cost.Amount))
            .OrderBy(cost => cost.ResourceId, StringComparer.Ordinal).ToArray();
    }
}
