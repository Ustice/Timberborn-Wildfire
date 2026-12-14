using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Cutting;
using Timberborn.GoodStackSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A tree or crop with only a harvest stack cannot acquire another component
    // type while every reference in the original component list is unchanged.
    // Keep mutable stock, role bindings, harvest status and yields live.
    private sealed record PlantBindings(object[] Components, GoodStack? Stack, bool HasDeathRemoval)
    {
        internal static PlantBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop) ||
                body.ConstructionResources is not null || inventories.Count > 1 ||
                inventories.Count == 1 && inventories[0].Declaration.Role != TimberbornNativeInventoryRole.GoodStack)
                return null;
            var stack = entity.GetComponent<GoodStack>();
            if ((stack is null) != (inventories.Count == 0)) return null;
            var components = entity.AllComponents.ToArray();
            return new(components, stack, TimberbornNativeYieldRemovalPolicy.ContainsRemoval(components));
        }

        // Called only after Matches succeeds in this synchronous dispatch.
        // The entire component list, including death-removal specs, matched.
        internal TimberbornRetainedBodyObservation ReadState(EntityComponent entity, TimberbornInitialMaterialBody body,
            TimberbornBodyInventoryDeclarations declarations, TimberbornInitialCaptureExclusion? exclusion)
        {
            bool supported = !HasDeathRemoval && TimberbornPlantEvidence.SupportsMatchedYield(entity, body);
            bool tree = supported && body.Shape == TimberbornInitialBodyShape.Tree;
            var cut = tree && Stack is not null ? entity.GetComponent<Cuttable>() : null;
            bool harvested = cut is not null && cut.CanShowLeftoverModel && cut.Yielder.IsYieldRemoved;
            bool empty = harvested && Stack!.Inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
            return new(declarations, exclusion, ReadDeathState(entity, body.Shape), tree,
                ReadInitialGrowth(entity, body.Shape), supported && !tree, empty, harvested);
        }

        internal bool Matches(EntityComponent entity, BlockObject block, CapturedNativeBody captured,
            TimberbornInitialWorldProjectionProvider provider)
        {
            var body = captured.Body;
            if (entity.EntityId != body.EntityId || block.Name != body.SpecId ||
                !ComponentIdentity.Same(Components, entity.AllComponents)) return false;
            if (Stack is not null)
            {
                var binding = captured.Inventories[0];
                var inventory = binding.Inventory;
                if (!Stack || !inventory || !ReferenceEquals(Stack.GetComponent<EntityComponent>(), entity) ||
                    !ReferenceEquals(Stack.Inventory, inventory) ||
                    !ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) ||
                    binding.Declaration.ComponentName != inventory.ComponentName) return false;
            }
            if (!provider.SameYieldReadings(entity, body.Yields) ||
                !SameInventoryMaterialReadings(body.Inventories, captured.Inventories)) return false;
            bool harvested = provider._plants.ObserveHarvest(entity, body) && ReadDeathState(entity, body.Shape) == true;
            return body.IsHarvestedTree == harvested;
        }
    }
}

internal static class ComponentIdentity
{
    // The game's read-only list is a value type. Keep it unboxed in this loop.
    internal static bool Same<T>(object[] captured, T current) where T : IReadOnlyList<object>
    {
        if (captured.Length != current.Count) return false;
        for (int i = 0; i < captured.Length; i++)
            if (!ReferenceEquals(captured[i], current[i])) return false;
        return true;
    }
}
