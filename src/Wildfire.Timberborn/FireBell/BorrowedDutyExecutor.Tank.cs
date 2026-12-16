using Timberborn.BehaviorSystem;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class BorrowedDutyExecutor
{
    internal Inventory? PendingTank => BeforePickup
        ? _waterTrip is { FromTank: true } trip ? trip.ReturnInventory : (_deliveryOnLoad?.Pickup as SavedTank)?.Tank
        : null;

    private bool CanFetch(BorrowedWaterTrip trip) => trip.FromTank ? TankReady(trip) : trip.CanFetch;

    // A full tank is eligible. Removing one unit makes space for its
    // return. If someone fills that space, normal recovery finds a depot.
    internal IEnumerable<(Inventory Input, Vector3 Pickup)> EmergencyTanks(Vector3 origin,
        IReadOnlyDictionary<Inventory, int> pending)
    {
        if (!_citizen.HasAssignedDistrict) yield break;
        var registry = _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>();
        const int range = FireBellStation.ResponseRange;
        foreach (var tank in registry.ActiveInventoriesWithStock(WardenEquipment.WaterId))
        {
            pending.TryGetValue(tank, out int ahead);
            if (!SpareWater(tank, ahead)) continue;
            foreach (var access in ReturnAccesses(tank))
                if ((access - origin).sqrMagnitude <= range * range) yield return (tank, access);
        }
    }

    private bool SpareWater(Inventory tank, int ahead) =>
        UsableReturnInventory(tank, requireCapacity: false) && HasSpareWater(tank, ahead);

    private static bool IsTankStockpile(Inventory tank) => tank && tank.Enabled &&
        tank.GetComponent<TemplateSpec>() is { } spec && TankContents.IsTank(spec.TemplateName) &&
        ReferenceEquals(tank.GetComponent<Stockpile>()?.Inventory, tank);

    // InputGoods lists what the tank design accepts. Clearing the player's
    // filter leaves that list and physical water intact, but sets its limit to zero.
    // A full tank still qualifies when a later withdrawal could make room.
    internal static bool CanHoldReturns(Inventory tank) => IsTankStockpile(tank) &&
        tank.PublicInput && tank.InputGoods.Contains(WardenEquipment.WaterId) &&
        tank.LimitedAmount(WardenEquipment.WaterId) > 0;

    internal static bool HasSpareWater(Inventory tank, int ahead) => IsTankStockpile(tank) &&
        WaterPickupSearch.HasSpareBucket(tank.Capacity, tank.UnreservedAmountInStock(WardenEquipment.WaterId), ahead);

    private bool TankReady(BorrowedWaterTrip trip)
    {
        var tank = trip.ReturnInventory;
        return trip.Bell is { AllowTankWater: true } && trip.Source is null && _citizen.HasAssignedDistrict &&
            SpareWater(tank, 0) && HasTankEntrance(tank, trip.PickupPoint) &&
            _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>()
                .ActiveInventoriesWithStock(WardenEquipment.WaterId).Contains(tank);
    }

    // Recheck the entrance on the walk without allocating a component
    // list, LINQ iterators and an array on every worker tick.
    private List<Accessible>? _tankEntrances;
    private bool HasTankEntrance(Inventory tank, Vector3 point)
    {
        var entrances = _tankEntrances ??= new();
        tank.GetComponents(entrances);
        bool found = false;
        foreach (var entrance in entrances)
        {
            if (!entrance.ValidAccessible || entrance.UnblockedSingleAccess != point) continue;
            found = true;
            break;
        }
        entrances.Clear();
        return found;
    }

    private bool AtTank(BorrowedWaterTrip trip) => _field.AtSafeEndpoint(ResponseOrigin, trip.PickupPoint);

    private ExecutorStatus CollectTankWater(BorrowedWaterTrip trip)
    {
        bool CanDraw() => Phase == BorrowedDutyPhase.AwaitingCredit && CurrentWaterActor(trip) &&
            TankReady(trip) && AtTank(trip) && trip.TargetUsable(_field);
        if (!CanDraw() || !_field.SafeRoute(trip.PickupPoint, trip.Approach))
            return AbortWater("tank_route_closed");
        var delivery = AimFrom(trip, trip.PickupPoint) ?? trip;
        return _equipment.TryFillFromTank(trip.ReturnInventory, CanDraw, () => PublishLoad(delivery))
            ? ExecutorStatus.Running : AbortWater("tank_reserve");
    }
}
