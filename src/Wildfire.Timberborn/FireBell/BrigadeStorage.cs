using Timberborn.BlockingSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.FireBell;

internal static class BrigadeStorage
{
    internal static bool OpenInDistrict(Inventory inventory, DistrictCenter district) =>
        inventory && inventory.Enabled && inventory.GetComponent<DistrictBuilding>() is { } building &&
        ReferenceEquals(building.District, district) &&
        inventory.GetComponent<IInventoryValidator>() is { ValidInventory: true } &&
        inventory.GetComponent<BlockableObject>() is { IsUnblocked: true };

    private static bool IsTankStockpile(Inventory tank) => tank && tank.Enabled &&
        tank.GetComponent<TemplateSpec>() is { } spec && TankContents.IsTank(spec.TemplateName) &&
        ReferenceEquals(tank.GetComponent<Stockpile>()?.Inventory, tank);

    // InputGoods lists what the tank design accepts. Clearing the player's
    // filter leaves that list and physical water intact, but sets its limit to zero.
    // A full tank still qualifies when a later withdrawal could make room.
    internal static bool AcceptsReturns(Inventory tank) => IsTankStockpile(tank) &&
        tank.PublicInput && tank.InputGoods.Contains(WardenEquipment.WaterId) &&
        tank.LimitedAmount(WardenEquipment.WaterId) > 0;

    internal static bool HasSpareWater(Inventory tank, int ahead) => IsTankStockpile(tank) &&
        WaterPickupSearch.HasSpareBucket(tank.Capacity, tank.UnreservedAmountInStock(WardenEquipment.WaterId), ahead);

    internal static Vector3[] Entrances(Inventory inventory)
    {
        var accesses = new List<Accessible>();
        inventory.GetComponents(accesses);
        return accesses.Where(access => access.ValidAccessible && access.UnblockedSingleAccess.HasValue)
            .Select(access => access.UnblockedSingleAccess!.Value).ToArray();
    }

    // A bell can receive a bucket without a keeper on shift. Its return
    // inventory has no public input, so it needs a separate district search.
    private static bool HasRoom(FireBellStation bell, DistrictCenter district) =>
        bell.Operational && OpenInDistrict(bell.Returns, district) &&
        bell.Returns.HasUnreservedCapacity(WardenEquipment.Bucket);

    internal static IEnumerable<Inventory> SpareBells(FireBellRoster roster, DistrictCenter district, Inventory? previous)
    {
        foreach (var bell in roster.Bells.Snapshot)
            if (bell && !ReferenceEquals(bell.Returns, previous) && HasRoom(bell, district))
                yield return bell.Returns;
    }

    // Coverage also counts a full tank if the brigade can draw from it
    // or return water later. The carrier still needs a route and a free
    // slot to deposit. Burn planning already excludes the bell itself.
    internal static bool HasStorageForTrip(FireBellStation bell, HashSet<Guid>? ignitionSites = null)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) return false;
        if (HasRoom(bell, district)) return true;

        bool OutsideBurn(Inventory store) =>
            ignitionSites is null || !ignitionSites.Contains(store.GetComponent<EntityComponent>().EntityId);

        var registry = district.GetComponent<DistrictInventoryRegistry>();
        foreach (var tank in registry.ActiveInventoriesWithCapacity(WardenEquipment.WaterId))
            if (OpenInDistrict(tank, district) && OutsideBurn(tank) &&
                tank.HasUnreservedCapacity(WardenEquipment.Bucket)) return true;
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
            if (OpenInDistrict(tank, district) && OutsideBurn(tank) &&
                (AcceptsReturns(tank) ||
                 bell.AllowTankWater && HasSpareWater(tank, 0))) return true;

        foreach (var store in SpareBells(bell.Mobilization.Roster, district, bell.Returns))
            if (OutsideBurn(store)) return true;
        return false;
    }
}
