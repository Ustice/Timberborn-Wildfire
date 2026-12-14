using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Paths, platforms and other simple bodies have no yields and at most a
    // construction inventory. The original capture rejected unknown or aliased
    // roles. An unchanged component list proves those roles are still absent.
    private sealed record SimpleBodyBindings(object[] Components, ConstructionSite? Site)
    {
        internal static SimpleBodyBindings? Observe(EntityComponent entity, TimberbornInitialMaterialBody body,
            IReadOnlyList<TimberbornDeclaredInventory> inventories)
        {
            if (body.Shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop ||
                body.Yields.Count != 0 || inventories.Count > 1 ||
                inventories.Count == 1 && inventories[0].Declaration.Role != TimberbornNativeInventoryRole.ConstructionSite)
                return null;
            var site = entity.GetComponent<ConstructionSite>();
            if ((site is null) != (inventories.Count == 0)) return null;
            return new(entity.AllComponents.ToArray(), site);
        }

        internal bool Matches(EntityComponent entity, BlockObject block, CapturedNativeBody captured)
        {
            var body = captured.Body;
            if (entity.EntityId != body.EntityId || block.Name != body.SpecId ||
                !ComponentIdentity.Same(Components, entity.AllComponents) || !MatchesConstruction(entity, body))
                return false;
            if (Site is null) return true;

            // A site can rebind or change its inventory without changing components.
            var binding = captured.Inventories[0];
            var inventory = binding.Inventory;
            return Site && inventory && ReferenceEquals(Site.GetComponent<EntityComponent>(), entity) &&
                ReferenceEquals(Site.Inventory, inventory) &&
                ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) &&
                binding.Declaration.ComponentName == inventory.ComponentName &&
                SameInventoryMaterialReadings(body.Inventories, captured.Inventories);
        }
    }
}
