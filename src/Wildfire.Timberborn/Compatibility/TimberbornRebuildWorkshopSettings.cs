using Timberborn.BlockSystem;
using Timberborn.Hauling;
using Timberborn.Workshops;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Full-cost replacement keeps orders, not the destroyed batch or furnace charge.</summary>
internal sealed record TimberbornRebuildWorkshopSettings(TimberbornRebuildWorkplaceSettings Workplace,
    string? RecipeId, bool? Prioritized)
{
    internal static TimberbornRebuildWorkshopSettings Capture(BlockObject source)
    {
        var machine = source.GetComponent<Manufactory>();
        return new(TimberbornRebuildWorkplaceSettings.Capture(source),
            machine.CurrentRecipe?.Id, source.GetComponent<HaulPrioritizable>()?.Prioritized);
    }

    internal void ApplyTo(BlockObject target)
    {
        var machine = target.GetComponent<Manufactory>();
        if (machine.CurrentRecipe?.Id != RecipeId)
            machine.SetRecipe(RecipeId is null ? null : machine.ProductionRecipes.Single(r => r.Id == RecipeId));
        if (Prioritized is bool priority) target.GetComponent<HaulPrioritizable>().Prioritized = priority;
        Workplace.ApplyTo(target);
        if (Capture(target) != this || machine.FuelRemaining != 0 || machine.ProductionProgress != 0)
            throw new InvalidOperationException("Replacement workshop rejected settings or inherited a batch.");
    }
}
