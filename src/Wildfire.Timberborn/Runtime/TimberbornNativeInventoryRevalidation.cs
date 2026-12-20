using Timberborn.BaseComponentSystem;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.GoodConsumingBuildingSystem;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.Reproduction;
using Timberborn.SimpleOutputBuildings;
using Timberborn.Stockpiles;
using Timberborn.Workshops;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mist;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Runtime;

internal static partial class TimberbornNativeInventoryRoles
{
    // Recheck actual bindings without recreating declarations and claims. The expected
    // topology was validated at capture; stock and availability are checked separately.
    internal static bool Matches(EntityComponent entity, IReadOnlyList<TimberbornDeclaredInventory> expected,
        List<Inventory> inventories)
    {
        if (entity is null || !entity) throw new InvalidOperationException("Native inventory discovery requires a live entity reference.");
        try
        {
            entity.GetComponents(inventories);
            return MatchesBindings(entity, expected, inventories);
        }
        finally { inventories.Clear(); }
    }

    private static bool MatchesBindings(EntityComponent entity, IReadOnlyList<TimberbornDeclaredInventory> expected,
        List<Inventory> inventories)
    {
        if (!MatchesInventoryComponents(inventories, expected)) return false;
        foreach (var inventory in inventories)
            if (!inventory || !ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native inventory does not belong to the exact live body.");
        int matched = 0;
        return Match<Stockpile>(TimberbornNativeInventoryRole.Stockpile, role => role.Inventory) &&
            Match<SimpleOutputInventory>(TimberbornNativeInventoryRole.SimpleOutput, role => role.Inventory) &&
            Match<GoodStack>(TimberbornNativeInventoryRole.GoodStack, role => role.Inventory) &&
            Match<BreedingPod>(TimberbornNativeInventoryRole.BreedingPod, role => role.Inventory) &&
            Match<GoodConsumingBuilding>(TimberbornNativeInventoryRole.GoodConsumingBuilding, role => role.Inventory) &&
            Match<Manufactory>(TimberbornNativeInventoryRole.Manufactory, role => role.Inventory) &&
            Match<RecoveredGoodStack>(TimberbornNativeInventoryRole.RecoveredGoodStack, role => role.Inventory) &&
            Match<FireBellStation>(TimberbornNativeInventoryRole.BucketReturns, role => role.Returns) &&
            Match<WardenStation>(TimberbornNativeInventoryRole.WardenStation, role => role.Inventory) &&
            Match<MistTower>(TimberbornNativeInventoryRole.MistWater, role => role.Inventory) &&
            Match<FertileAshOutput>(TimberbornNativeInventoryRole.FertileAshOutput, role => role.Inventory) &&
            Match<SoapDish>(TimberbornNativeInventoryRole.SoapDish, role => role.Inventory) &&
            Match<ConstructionSite>(TimberbornNativeInventoryRole.ConstructionSite, role => role.Inventory) && matched == expected.Count;

        bool Match<T>(TimberbornNativeInventoryRole role, Func<T, Inventory> readInventory) where T : BaseComponent
        {
            var component = entity.GetComponent<T>(); // Native lookup still rejects duplicate roles.
            if (component is null) return true;
            if (!component || !ReferenceEquals(component.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native inventory role does not belong to the exact live body.");
            matched++;
            return MatchesRole(role, readInventory(component), expected);
        }
    }

    internal static bool MatchesInventoryComponents(IReadOnlyList<Inventory> current, IReadOnlyList<TimberbornDeclaredInventory> expected)
    {
        if (current.Count != expected.Count) return false;
        for (int index = 0; index < current.Count; index++)
        {
            var inventory = current[index];
            if (inventory is null) return false;
            for (int previous = 0; previous < index; previous++)
                if (ReferenceEquals(current[previous], inventory)) return false;
            bool found = false;
            for (int i = 0; i < expected.Count; i++)
            {
                var binding = expected[i];
                if (ReferenceEquals(binding.Inventory, inventory) && binding.Declaration.ComponentName == inventory.ComponentName)
                { found = true; break; }
            }
            if (!found) return false;
        }
        return true;
    }

    internal static bool MatchesRole(TimberbornNativeInventoryRole role, Inventory inventory, IReadOnlyList<TimberbornDeclaredInventory> expected)
    {
        for (int i = 0; i < expected.Count; i++)
            if (expected[i].Declaration.Role == role) return ReferenceEquals(expected[i].Inventory, inventory);
        return false;
    }
}
