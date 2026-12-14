using Timberborn.Buildings;

namespace Wildfire.Timberborn.Compatibility;

internal static class TimberbornConstructionMaterials
{
    internal static IReadOnlyList<TimberbornBurnDamageResourceStack> Read(BuildingSpec spec)
    {
        if (spec is null || spec.BuildingCost.IsDefault)
            throw new InvalidOperationException("Native building has no settled construction definition.");
        return spec.BuildingCost.Select(cost => new TimberbornBurnDamageResourceStack(cost.Id, cost.Amount))
            .OrderBy(cost => cost.ResourceId, StringComparer.Ordinal).ToArray();
    }
}
