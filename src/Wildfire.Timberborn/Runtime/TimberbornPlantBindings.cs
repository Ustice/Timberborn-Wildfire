using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A tree or crop with only a harvest stack cannot acquire another component
    // type while every reference in the original component list is unchanged.
    // Keep mutable stock, role bindings, harvest status and yields live.
    private sealed record PlantBindings(object[] Components, GoodStack? Stack)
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
            return new(entity.AllComponents.ToArray(), stack);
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
    internal static bool Same(object[] captured, IReadOnlyList<object> current)
    {
        if (captured.Length != current.Count) return false;
        for (int i = 0; i < captured.Length; i++)
            if (!ReferenceEquals(captured[i], current[i])) return false;
        return true;
    }
}
