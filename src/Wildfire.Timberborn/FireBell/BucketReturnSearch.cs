using Timberborn.Common;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

// A search reads the worker's current district and entrances. The executor
// owns the walk, changing the saved destination and depositing the water.
internal readonly struct BucketReturnSearch
{
    private readonly Citizen _citizen;
    private readonly WardenEquipment _equipment;
    private readonly FireSafetyField _field;
    private readonly FireBellRoster _roster;

    internal BucketReturnSearch(Citizen citizen, WardenEquipment equipment, FireSafetyField field, FireBellRoster roster)
    {
        _citizen = citizen;
        _equipment = equipment;
        _field = field;
        _roster = roster;
    }

    // A prospective volunteer has no cargo. Keep this frequent admission
    // check direct-only and reserve the bypass search for actual returns.
    internal Inventory? FindForTrip(Vector3 origin, FireBellStation bell)
    {
        if (!_citizen.HasAssignedDistrict) return null;
        foreach (var (store, point) in DistrictStores(origin, null))
            if (_field.SafeRoute(origin, point)) return store;

        // Prefer the home rack, then try neighboring bells in roster order.
        if (CanReceiveNow(bell.Returns) && CanReach(origin, bell.Returns))
            return bell.Returns;

        foreach (var store in BrigadeStorage.SpareBells(_roster, _citizen.AssignedDistrict, bell.Returns))
            if (CanReach(origin, store)) return store;

        // A full tank can make room later. Recovery still needs a free slot.
        foreach (var tank in DistrictWaterStock())
            if (CanAcceptLater(tank) && CanReach(origin, tank)) return tank;
        return null;
    }

    private bool CanReach(Vector3 origin, Inventory store)
    {
        foreach (var point in BrigadeStorage.Entrances(store))
            if (_field.SafeRoute(origin, point)) return true;
        return false;
    }

    private ReadOnlyHashSet<Inventory> DistrictWaterStock() =>
        _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>()
            .ActiveInventoriesWithStock(WardenEquipment.WaterId);

    internal bool CanPlanReturn(Inventory? store) => store is not null && _citizen.HasAssignedDistrict &&
        (CanReceiveNow(store) || CanAcceptLater(store) && DistrictWaterStock().Contains(store));

    private bool CanAcceptLater(Inventory tank) => BrigadeStorage.AcceptsReturns(tank) && IsOpen(tank);

    // An actual bucket gets one bypass attempt after every direct entrance
    // fails. The first viable store at a shared entrance owns that stop.
    internal (Inventory Store, DeliveryRoute Route)? PlanRecovery(Vector3 origin, Inventory? previous,
        bool returningTank, PendingWaterReturns pending)
    {
        var candidates = RecoveryStores(origin, previous, returningTank);
        var owners = new Dictionary<Vector3, Inventory>();
        IEnumerable<Vector3> Entrances()
        {
            foreach (var (store, point) in candidates)
                if (pending.HasRoom(store) && owners.TryAdd(point, store)) yield return point;
        }

        if (!_field.TryPlanReturn(origin, Entrances(), out var route)) return null;
        return (owners[route.End], route);
    }

    private IEnumerable<(Inventory Store, Vector3 Point)> RecoveryStores(Vector3 origin, Inventory? previous, bool returningTank)
    {
        if (previous is not null && CanReceiveNow(previous))
            foreach (var point in BrigadeStorage.Entrances(previous)) yield return (previous, point);

        foreach (var destination in DistrictStores(origin, previous)) yield return destination;

        // A stranded bucket may use another surviving bell in this district.
        // A former Warden still needs ordinary district storage for the pack.
        if (returningTank) yield break;
        foreach (var store in BrigadeStorage.SpareBells(_roster, _citizen.AssignedDistrict, previous))
            foreach (var point in BrigadeStorage.Entrances(store)) yield return (store, point);
    }

    private IEnumerable<(Inventory Store, Vector3 Point)> DistrictStores(Vector3 origin, Inventory? previous)
    {
        var registry = _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>();
        // Snapshot the registry before checking any entrances.
        var alternatives = new List<Inventory>();
        foreach (var store in registry.ActiveInventoriesWithCapacity(WardenEquipment.WaterId))
            if (!ReferenceEquals(store, previous)) alternatives.Add(store);

        var candidates = new List<(Inventory Store, Vector3 Point)>();
        foreach (var store in alternatives)
        {
            if (!CanReceiveNow(store)) continue;
            foreach (var point in BrigadeStorage.Entrances(store)) candidates.Add((store, point));
        }
        // Keep native order for ties, even if two stores share an entrance.
        return candidates.OrderBy(item => (item.Point - origin).sqrMagnitude);
    }

    // Walking holds no capacity reservation. At the deposit our own
    // reservation may already occupy the last slot.
    internal bool IsOpen(Inventory store) => AccessTo(store) != Access.Closed;

    internal bool CanReceiveNow(Inventory store)
    {
        var access = AccessTo(store);
        if (access == Access.Closed || !store.HasUnreservedCapacity(WardenEquipment.Bucket)) return false;
        return access == Access.BellRack || _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>()
            .ActiveInventoriesWithCapacity(WardenEquipment.WaterId).Contains(store);
    }

    private enum Access { Closed, DistrictStore, BellRack }

    private Access AccessTo(Inventory store)
    {
        if (ReferenceEquals(store, _equipment.Inventory) || !BrigadeStorage.OpenInDistrict(store, _citizen.AssignedDistrict))
            return Access.Closed;

        // Only the bell's own rack can receive water outside the district registry.
        if (store.GetComponent<FireBellStation>() is { } bell && ReferenceEquals(store, bell.Returns))
            return bell.Operational ? Access.BellRack : Access.Closed;
        return Access.DistrictStore;
    }
}
