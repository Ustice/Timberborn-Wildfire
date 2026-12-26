using Timberborn.BlockingSystem;
using Timberborn.CharacterNavigation;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using UnityEngine;

namespace Wildfire.Timberborn.Resources;

// Timberborn can find a reachable store without knowing about smoke.
// Read alternatives only when the caller rejects the preferred store.
internal static class DistrictDeliverySites
{
    internal static IEnumerable<Inventory> InDistrict(Citizen citizen, Navigator navigator, GoodAmount unit)
    {
        if (!citizen.HasAssignedDistrict) yield break;
        var picker = citizen.AssignedDistrict.GetComponent<DistrictInventoryPicker>();
        var preferred = picker.ClosestInventoryWithCapacity(navigator.CurrentAccessOrPosition(), unit, out _);
        if (preferred) yield return preferred;

        foreach (var other in Alternatives(citizen, navigator, unit, preferred))
            yield return other;
    }

    private static IEnumerable<Inventory> Alternatives(Citizen citizen, Navigator navigator, GoodAmount unit,
        Inventory? rejected)
    {
        if (!citizen.HasAssignedDistrict) yield break;
        var start = navigator.CurrentAccessOrPosition();
        var district = citizen.AssignedDistrict;
        var registry = district.GetComponent<DistrictInventoryRegistry>();

        // Finish reading the registry before any reservation can change it.
        // Preserve native enumeration order for ties, then recheck each offer live.
        var stores = new List<Inventory>();
        foreach (var store in registry.ActiveInventoriesWithCapacity(unit.GoodId))
            if (store && store != rejected) stores.Add(store);

        foreach (var store in stores.OrderBy(s => Vector3.Distance(start, s.Transform.position)))
        {
            if (!citizen.HasAssignedDistrict || !ReferenceEquals(citizen.AssignedDistrict, district)) yield break;
            if (CanReceive(registry, store, unit, start)) yield return store;
        }
    }

    private static bool CanReceive(DistrictInventoryRegistry registry, Inventory store, GoodAmount unit, Vector3 start)
    {
        if (!store || !store.Enabled || !store.HasUnreservedCapacity(unit)) return false;
        if (!registry.ActiveInventoriesWithCapacity(unit.GoodId).Contains(store)) return false;
        if (!store.GetComponent<IInventoryValidator>().ValidInventory ||
            !store.GetComponent<BlockableObject>().IsUnblocked) return false;
        var access = store.GetEnabledComponent<Accessible>();
        return access is not null && access.IsReachableUnlimitedRange(start);
    }
}
