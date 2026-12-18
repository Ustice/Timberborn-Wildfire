using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class FireBellMobilization
{
    // A bell can receive a bucket without a keeper on shift. Its return
    // inventory has no public input, so it needs a separate district search.
    private static bool HasRoom(FireBellStation bell, DistrictCenter district) =>
        bell.Operational && BorrowedDutyExecutor.OpenInDistrict(bell.Returns, district) &&
        bell.Returns.HasUnreservedCapacity(WardenEquipment.Bucket);

    internal static IEnumerable<Inventory> SpareBells(FireBellRoster roster, DistrictCenter district, Inventory? previous)
    {
        foreach (var bell in roster.Bells.Snapshot)
            if (bell && !ReferenceEquals(bell.Returns, previous) && HasRoom(bell, district))
                yield return bell.Returns;
    }

    // The review already excludes the post being lit. Exclude every other
    // storage building in the ignition set too. Dispatch checks the walks.
    internal static bool HasBucketStorage(FireBellStation bell, HashSet<Guid>? ignitionSites = null)
    {
        var district = bell.GetComponent<DistrictBuilding>()?.District;
        if (district is null) return false;
        if (HasRoom(bell, district)) return true;

        bool OutsideBurn(Inventory store) =>
            ignitionSites is null || !ignitionSites.Contains(store.GetComponent<EntityComponent>().EntityId);

        var registry = district.GetComponent<DistrictInventoryRegistry>();
        foreach (var tank in registry.ActiveInventoriesWithCapacity(WardenEquipment.WaterId))
            if (BorrowedDutyExecutor.OpenInDistrict(tank, district) && OutsideBurn(tank) &&
                tank.HasUnreservedCapacity(WardenEquipment.Bucket)) return true;
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
            if (BorrowedDutyExecutor.OpenInDistrict(tank, district) && OutsideBurn(tank) &&
                (BorrowedDutyExecutor.CanHoldReturns(tank) ||
                 bell.AllowTankWater && BorrowedDutyExecutor.HasSpareWater(tank, 0))) return true;

        foreach (var store in SpareBells(bell.Mobilization.Roster, district, bell.Returns))
            if (OutsideBurn(store)) return true;
        return false;
    }
}
