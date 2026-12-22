using Timberborn.BlockingSystem;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using UnityEngine;

namespace Wildfire.Timberborn.Fertilizer;

// The workplace and its panel count the same free stock. The worker must
// also confirm a valid store and a usable entrance when collecting or returning it.
internal static class FertilizerStorage
{
    internal static bool OffersAsh(Inventory inventory) =>
        inventory.Enabled && inventory.PublicOutput && inventory.Gives(FertilizerSatchelStock.GoodId);

    private static bool IsOpen(Inventory inventory) =>
        inventory.GetComponent<BlockableObject>() is { IsUnblocked: true };

    // A fire closure can leave stock enabled and visible to the district.
    // Only mention a closure if there is actually unclaimed ash behind it.
    internal static (int Available, bool Blocked) Supply(Inventory inventory)
    {
        if (!OffersAsh(inventory)) return default;
        int free = inventory.UnreservedAmountInStock(FertilizerSatchelStock.GoodId);
        if (free <= 0) return default;
        return IsOpen(inventory) ? (free, false) : (0, true);
    }

    internal static bool ValidAndOpen(Inventory inventory) =>
        inventory.GetComponent<IInventoryValidator>() is { ValidInventory: true } && IsOpen(inventory);

    // Snapshot before booking. At arrival read the entrances again in case
    // one closed during the walk. Native validity alone misses obstructions.
    internal static IEnumerable<Vector3> Entrances(Inventory inventory)
    {
        var accesses = new List<Accessible>();
        inventory.GetComponents(accesses);
        foreach (var access in accesses)
            if (access.ValidAccessible && access.UnblockedSingleAccess is { } point) yield return point;
    }
}
