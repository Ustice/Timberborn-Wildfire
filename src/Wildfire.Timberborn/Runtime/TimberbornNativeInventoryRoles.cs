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
internal sealed record TimberbornDeclaredInventory(TimberbornInventoryDeclaration Declaration, Inventory Inventory)
{
    internal bool Matches(Inventory inventory) =>
        ReferenceEquals(Inventory, inventory) && Declaration.ComponentName == inventory.ComponentName;
}

internal static class TimberbornNativeInventoryRoles
{
    internal sealed record Claim(TimberbornNativeInventoryRole Role, Inventory Inventory);

    // Caller owns the world observation guard and exact entity liveness/revalidation boundary.
    // This method never reads quantities, filters, recipes, reservations or Enabled.
    internal static IReadOnlyList<TimberbornDeclaredInventory> Capture(EntityComponent entity)
    {
        if (entity is null || !entity) throw new InvalidOperationException("Native inventory discovery requires a live entity reference.");
        var inventories = entity.GetComponentsAllocating<Inventory>();
        var claims = new List<Claim>();
        foreach (var link in Roles)
            if (link.Read(entity) is { } found) claims.Add(new(link.Role, found.Inventory));
        var result = ValidateClaims(inventories, claims);
        RequireOwners(entity, inventories);
        return result;
    }

    // Recheck actual bindings without rebuilding the list of declarations and claims. The expected
    // topology was validated at capture; stock and availability are checked separately.
    internal static bool Matches(EntityComponent entity, IReadOnlyList<TimberbornDeclaredInventory> expected,
        NativeListSnapshot<object>.Stamp components, List<Inventory> inventories)
    {
        if (entity is null || !entity) throw new InvalidOperationException("Native inventory discovery requires a live entity reference.");
        // The same component list rules out new roles and inventories, but an
        // existing role can still rebind and its inventory can change name or owner.
        if (components.Matches(NativeListSnapshot<object>.Revision(entity.AllComponents)))
        {
            bool matches = MatchesDeclared(entity, expected);
#if WILDFIRE_VERIFY_PROJECTION
            if (matches != DiscoverBindings(entity, expected, inventories))
                throw new InvalidOperationException("Retained inventory roles differ from native discovery.");
#endif
            return matches;
        }
        return DiscoverBindings(entity, expected, inventories);
    }

    private static bool MatchesDeclared(EntityComponent entity, IReadOnlyList<TimberbornDeclaredInventory> expected)
    {
        for (int i = 0; i < expected.Count; i++)
        {
            var binding = expected[i];
            RequireOwner(entity, binding.Inventory);
            var role = ByRole[binding.Declaration.Role];
            if (role.Read(entity) is not { } current || !binding.Matches(current.Inventory)) return false;
        }
        return true;
    }

    private static bool DiscoverBindings(EntityComponent entity, IReadOnlyList<TimberbornDeclaredInventory> expected,
        List<Inventory> inventories)
    {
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
        RequireOwners(entity, inventories);
        int matched = 0;
        foreach (var link in Roles)
        {
            if (link.Read(entity) is not { } found) continue;
            if (!MatchesRole(link.Role, found.Inventory, expected)) return false;
            matched++;
        }
        return matched == expected.Count;
    }

    private static void RequireOwners(EntityComponent entity, IReadOnlyList<Inventory> inventories)
    {
        for (int i = 0; i < inventories.Count; i++)
            RequireOwner(entity, inventories[i]);
    }

    private static void RequireOwner(EntityComponent entity, Inventory inventory)
    {
        if (!inventory || !ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Native inventory does not belong to the exact live body.");
    }

    // An absent component has no claim. A component with a missing inventory
    // still has a claim and must fail topology validation.
    private readonly record struct RoleInventory(Inventory Inventory);
    private readonly record struct RoleLookup(TimberbornNativeInventoryRole Role, Func<EntityComponent, RoleInventory?> Read);
    private static readonly RoleLookup[] Roles =
    {
        From<Stockpile>(TimberbornNativeInventoryRole.Stockpile, role => role.Inventory),
        From<SimpleOutputInventory>(TimberbornNativeInventoryRole.SimpleOutput, role => role.Inventory),
        From<GoodStack>(TimberbornNativeInventoryRole.GoodStack, role => role.Inventory),
        From<BreedingPod>(TimberbornNativeInventoryRole.BreedingPod, role => role.Inventory),
        From<GoodConsumingBuilding>(TimberbornNativeInventoryRole.GoodConsumingBuilding, role => role.Inventory),
        From<Manufactory>(TimberbornNativeInventoryRole.Manufactory, role => role.Inventory),
        From<RecoveredGoodStack>(TimberbornNativeInventoryRole.RecoveredGoodStack, role => role.Inventory),
        From<FireBellStation>(TimberbornNativeInventoryRole.BucketReturns, role => role.Returns),
        From<WardenStation>(TimberbornNativeInventoryRole.WardenStation, role => role.Inventory),
        From<MistTower>(TimberbornNativeInventoryRole.MistWater, role => role.Inventory),
        From<FertileAshOutput>(TimberbornNativeInventoryRole.FertileAshOutput, role => role.Inventory),
        From<SoapDish>(TimberbornNativeInventoryRole.SoapDish, role => role.Inventory),
        From<ConstructionSite>(TimberbornNativeInventoryRole.ConstructionSite, role => role.Inventory),
    };

    private static readonly Dictionary<TimberbornNativeInventoryRole, RoleLookup> ByRole = Roles.ToDictionary(link => link.Role);

    private static RoleLookup From<T>(TimberbornNativeInventoryRole role, Func<T, Inventory> inventory) where T : BaseComponent =>
        new(role, entity =>
        {
            var component = entity.GetComponent<T>(); // Native lookup rejects duplicate roles.
            if (component is null) return null;
            if (!component || !ReferenceEquals(component.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native inventory role does not belong to the exact live body.");
            return new RoleInventory(inventory(component));
        });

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
                if (!expected[i].Matches(inventory)) continue;
                found = true;
                break;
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
