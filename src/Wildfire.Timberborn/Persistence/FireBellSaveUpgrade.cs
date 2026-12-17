using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Persistence;

// The original Folktails bell recorded only the native construction store.
// Upgrade the copied witness before the ordinary strict comparison. Never
// rebuild the saved definition from today's live costs, footprint or fuel.
internal static class FireBellSaveUpgrade
{
    private static readonly TimberbornInventoryDeclaration Construction =
        new(TimberbornNativeInventoryRole.ConstructionSite, "ConstructionSite");
    private static readonly TimberbornInventoryDeclaration Returns =
        new(TimberbornNativeInventoryRole.BucketReturns, "Wildfire.BucketReturns");

    internal static TimberbornOwnedConsequenceSnapshot Apply(TimberbornOwnedConsequenceSnapshot history,
        IReadOnlyList<TimberbornInitialMaterialBody> retained)
    {
        if (history.NativeDefinitions is not { HasInventoryDeclarations: true } definitions) return history;
        OwnedNativeDefinitionWitness[]? changed = null;
        int current = 0;
        for (int i = 0; i < definitions.Definitions.Count; i++)
        {
            if (history.Owners[i].Retention != OwnedBodyRetention.RetainedBody) continue;
            var saved = definitions.Definitions[i];
            var body = retained[current++];
            if (saved.SpecId != "FireBell.Folktails(Clone)" || saved.Shape != TimberbornInitialBodyShape.Structure ||
                saved.InventoryDeclarations is not { Count: 1 } original || original[0] != Construction ||
                body.EntityId != saved.EntityId ||
                !body.Inventories.Any(row => row.Declaration == Returns && row.Stock.Count == 0)) continue;

            changed ??= definitions.Definitions.ToArray();
            changed[i] = new(saved.EntityId, saved.SpecId, saved.Shape, saved.BodyProfile, saved.LocalFootprint,
                saved.Yields, saved.BuildingCost, new[] { Construction, Returns });
        }
        return changed is null ? history : new(history.Owners, history.Natural, history.StorageCredits,
            OwnedNativeDefinitionSet.WithInventoryDeclarations(changed));
    }
}
