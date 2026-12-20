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

// References are transient, only for this settled native observation. Persist immutable declarations, never these bindings.
internal sealed record TimberbornDeclaredInventory(TimberbornInventoryDeclaration Declaration, Inventory Inventory);

internal static partial class TimberbornNativeInventoryRoles
{
    internal sealed record Claim(TimberbornNativeInventoryRole Role, Inventory Inventory);

    // Caller owns the world observation guard and exact entity liveness/revalidation boundary.
    // This method never reads quantities, filters, recipes, reservations or Enabled.
    internal static IReadOnlyList<TimberbornDeclaredInventory> Capture(EntityComponent entity)
    {
        if (entity is null || !entity) throw new InvalidOperationException("Native inventory discovery requires a live entity reference.");
        var inventories = entity.GetComponentsAllocating<Inventory>();
        var claims = new List<Claim>();
        Add<Stockpile>(TimberbornNativeInventoryRole.Stockpile, role => role.Inventory);
        Add<SimpleOutputInventory>(TimberbornNativeInventoryRole.SimpleOutput, role => role.Inventory);
        Add<GoodStack>(TimberbornNativeInventoryRole.GoodStack, role => role.Inventory);
        Add<BreedingPod>(TimberbornNativeInventoryRole.BreedingPod, role => role.Inventory);
        Add<GoodConsumingBuilding>(TimberbornNativeInventoryRole.GoodConsumingBuilding, role => role.Inventory);
        Add<Manufactory>(TimberbornNativeInventoryRole.Manufactory, role => role.Inventory);
        Add<RecoveredGoodStack>(TimberbornNativeInventoryRole.RecoveredGoodStack, role => role.Inventory);
        Add<FireBellStation>(TimberbornNativeInventoryRole.BucketReturns, role => role.Returns);
        Add<WardenStation>(TimberbornNativeInventoryRole.WardenStation, role => role.Inventory);
        Add<MistTower>(TimberbornNativeInventoryRole.MistWater, role => role.Inventory);
        Add<FertileAshOutput>(TimberbornNativeInventoryRole.FertileAshOutput, role => role.Inventory);
        Add<SoapDish>(TimberbornNativeInventoryRole.SoapDish, role => role.Inventory);
        Add<ConstructionSite>(TimberbornNativeInventoryRole.ConstructionSite, role => role.Inventory);
        var result = ValidateClaims(inventories, claims);
        foreach (var inventory in inventories)
            if (!inventory || !ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native inventory does not belong to the exact live body.");
        return result;

        void Add<T>(TimberbornNativeInventoryRole role, Func<T, Inventory> inventory) where T : BaseComponent
        {
            // Native cached lookup rejects multiple components of the same role. Missing
            // roles allocate nothing; quantities and enabled state are still read separately.
            var component = entity.GetComponent<T>();
            if (component is null) return;
            if (!component || !ReferenceEquals(component.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native inventory role does not belong to the exact live body.");
            claims.Add(new(role, inventory(component)));
        }

    }

    // Validate the entire declared topology before a consumer is allowed to sum any physical material.
    internal static IReadOnlyList<TimberbornDeclaredInventory> ValidateClaims(IReadOnlyList<Inventory> inventories, IReadOnlyList<Claim> claims)
    {
        for (int index = 0; index < inventories.Count; index++)
        {
            if (inventories[index] is null) throw new InvalidOperationException("Native body contains a missing or repeated inventory reference.");
            for (int previous = 0; previous < index; previous++)
                if (ReferenceEquals(inventories[index], inventories[previous]))
                    throw new InvalidOperationException("Native body contains a missing or repeated inventory reference.");
        }
        if (claims.Count == 0 && inventories.Count == 0) return Array.Empty<TimberbornDeclaredInventory>();
        var result = new TimberbornDeclaredInventory[claims.Count];
        for (int index = 0; index < claims.Count; index++)
        {
            var claim = claims[index];
            if (claim is null) throw new InvalidOperationException("Native body has an ambiguous inventory role.");
            var inventory = claim.Inventory;
            bool owned = false;
            for (int owner = 0; owner < inventories.Count; owner++)
                if (ReferenceEquals(inventories[owner], inventory)) { owned = true; break; }
            if (inventory is null || !owned)
                throw new InvalidOperationException("Native role lacks an inventory in its body's declared components.");
            var identity = new TimberbornInventoryDeclaration(claim.Role, inventory.ComponentName);
            // Native bodies have only a few roles. Compare those exact bindings directly,
            // avoiding multiple temporary sets and lists for the common one-inventory body.
            for (int previous = 0; previous < index; previous++)
            {
                var earlier = result[previous];
                if (earlier.Declaration.Role == claim.Role)
                    throw new InvalidOperationException("Native body has an ambiguous inventory role.");
                if (ReferenceEquals(earlier.Inventory, inventory))
                    throw new InvalidOperationException("Native inventory is aliased by multiple roles.");
                if (earlier.Declaration.ComponentName == identity.ComponentName)
                    throw new InvalidOperationException("Native body has duplicate inventory component names.");
            }
            result[index] = new(identity, inventory);
        }
        if (result.Length != inventories.Count)
        {
            var missing = inventories.First(item => !result.Any(binding => ReferenceEquals(binding.Inventory, item)));
            throw new InvalidOperationException($"Native inventory '{missing.ComponentName}' has no supported owning role.");
        }
        Array.Sort(result, (a, b) => a.Declaration.Role.CompareTo(b.Declaration.Role));
        return Array.AsReadOnly(result);
    }
}
