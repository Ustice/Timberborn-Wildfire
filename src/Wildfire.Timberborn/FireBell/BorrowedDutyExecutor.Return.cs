using Timberborn.BlockingSystem;
using Timberborn.BehaviorSystem;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class BorrowedDutyExecutor
{
    private BorrowedDutyBehavior _returnBehavior = null!;
    private Inventory? _returnInventory;
    private bool _returnOnly;
    private DeliveryRoute _returnRoute;
    private bool ReturnEligible => _returnBehavior.RecoveryReady && !_resources.IsIndeterminate &&
        !_mortal.Dead && !_mortal.ShouldDie && !_needs.AnyNeedIsInCriticalState() &&
        _citizen.HasAssignedDistrict && !_carrier.IsCarrying && BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory) && _field.ObservationAvailable;
    internal bool HasReservations => _reserver.StockReservation.Inventory is not null || _reserver.CapacityReservation.Inventory is not null;
    internal Vector3 ResponseOrigin => _navigator.CurrentAccessOrPosition();

    internal bool TryRecoverWater()
    {
        if (!string.IsNullOrEmpty(_manager.RunningExecutor.Name) || !ReturnEligible || HasReservations) return false;
        var previous = _returnBehavior.ReturnDestination;
        var origin = ResponseOrigin;
        // A retired Warden may have no tank assigned. Check direct entrances
        // first, then allow one smoke bypass across the whole district search.
        var owners = new Dictionary<Vector3, Inventory>();
        IEnumerable<Vector3> Entrances()
        {
            foreach (var (store, point) in RecoveryStores(origin, previous))
                if (_resources.WaterReturns.HasRoom(store) && owners.TryAdd(point, store)) yield return point;
        }

        if (!_field.TryPlanReturn(origin, Entrances(), out var route)) return false;
        var inventory = owners[route.End];
        if (!ReferenceEquals(inventory, previous) && !_returnBehavior.TryReplaceReturnDestination(previous, inventory))
            return false;
        return TryLaunchReturn(inventory, route);
    }

    // A prospective volunteer has no cargo. Keep this frequent admission
    // check direct-only and reserve the bypass search for actual returns.
    internal Inventory? FindReturnInventory(Vector3 origin, FireBellStation bell)
    {
        if (!_citizen.HasAssignedDistrict) return null;
        foreach (var (store, point) in DistrictStores(origin, null))
            if (_field.SafeRoute(origin, point)) return store;

        // A new trip can rely on its own bell without a district tank.
        if (UsableReturnInventory(bell.Returns, requireCapacity: true))
            foreach (var point in ReturnAccesses(bell.Returns))
                if (_field.SafeRoute(origin, point)) return bell.Returns;

        // A neighboring bell with space can take a cancelled bucket even
        // when the home bell is full or its entrance cannot be reached.
        foreach (var store in FireBellMobilization.SpareBells(_roster, _citizen.AssignedDistrict, bell.Returns))
            foreach (var point in ReturnAccesses(store))
                if (_field.SafeRoute(origin, point)) return store;

        // A full district tank can be a destination for a future return.
        // This is only a plan. The recovery job still needs real free space
        // and a native reservation before it can put a bucket back.
        foreach (var tank in DistrictWaterStock())
        {
            if (!CanHoldReturns(tank) || !UsableReturnInventory(tank, requireCapacity: false)) continue;
            foreach (var point in ReturnAccesses(tank))
                if (_field.SafeRoute(origin, point)) return tank;
        }
        return null;
    }

    private global::Timberborn.Common.ReadOnlyHashSet<Inventory> DistrictWaterStock() =>
        _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>()
            .ActiveInventoriesWithStock(WardenEquipment.WaterId);

    private bool CanPlanReturn(Inventory store) => _citizen.HasAssignedDistrict &&
        (UsableReturnInventory(store, requireCapacity: true) ||
         CanHoldReturns(store) && UsableReturnInventory(store, requireCapacity: false) &&
         DistrictWaterStock().Contains(store));

    private IEnumerable<(Inventory Store, Vector3 Point)> RecoveryStores(Vector3 origin, Inventory? previous)
    {
        if (previous is not null && UsableReturnInventory(previous, requireCapacity: true))
            foreach (var point in ReturnAccesses(previous)) yield return (previous, point);

        foreach (var destination in DistrictStores(origin, previous)) yield return destination;

        // A stranded bucket may use another surviving bell in this district.
        // A former Warden still needs ordinary district storage for the pack.
        if (_returnBehavior.ReturningTank) yield break;
        foreach (var store in FireBellMobilization.SpareBells(_roster, _citizen.AssignedDistrict, previous))
            foreach (var point in ReturnAccesses(store)) yield return (store, point);
    }

    private IEnumerable<(Inventory Store, Vector3 Point)> DistrictStores(Vector3 origin, Inventory? previous)
    {
        var registry = _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>();
        var alternatives = new List<Inventory>();
        foreach (var store in registry.ActiveInventoriesWithCapacity(WardenEquipment.WaterId))
            if (!ReferenceEquals(store, previous)) alternatives.Add(store);
        foreach (var candidate in alternatives
            .Where(store => UsableReturnInventory(store, requireCapacity: true))
            .SelectMany(store => ReturnAccesses(store).Select(point => (Store: store, Point: point)))
            .OrderBy(item => (item.Point - origin).sqrMagnitude))
            yield return candidate;
    }

    private bool TryLaunchReturn(Inventory inventory, DeliveryRoute route)
    {
        if (!string.IsNullOrEmpty(_manager.RunningExecutor.Name) || !ReturnEligible || HasReservations ||
            !ReferenceEquals(inventory, _returnBehavior.ReturnDestination) ||
            !UsableReturnInventory(inventory, requireCapacity: true) || !ReturnAccesses(inventory).Contains(route.End))
            return false;
        TimberbornOwnedWalker.Verify();
        if (!_resources.WaterReturns.TryStart(this, inventory)) return false;
        _returnInventory = inventory;
        _returnRoute = route;
        _destination = route.End;
        _progress.Begin();
        _progress.Return();
        _returnOnly = true;
        _restored = false;
        _donor = null;
        try { if (LaunchReturnLeg(escaping: !_returnRoute.Via.HasValue)) return true; }
        catch { FinishReturn(); throw; }
        FinishReturn();
        return false;
    }

    // Only the final entrance belongs in the save. A bend is transient and
    // must never count as a deposit, even beside an adjacent tank.
    private bool LaunchReturnLeg(bool escaping) =>
        _field.SafeRoute(ResponseOrigin, _returnRoute.Current, escaping) && _movement.Launch(_returnRoute.Current);

    // Native storage is reached at the building access. A worker inside the
    // building can have a different physical position from that entrance.
    private bool AtReturnStorage(Inventory inventory) =>
        _returnRoute.IsFinalAccess(ReturnAccesses(inventory)) && _field.AtSafeEndpoint(ResponseOrigin, _returnRoute.End);

    internal static bool OpenInDistrict(Inventory inventory, DistrictCenter district) =>
        inventory && inventory.Enabled && inventory.GetComponent<DistrictBuilding>() is { } building &&
        ReferenceEquals(building.District, district) &&
        inventory.GetComponent<IInventoryValidator>() is { ValidInventory: true } &&
        inventory.GetComponent<BlockableObject>() is { IsUnblocked: true };

    private bool UsableReturnInventory(Inventory inventory, bool requireCapacity)
    {
        if (ReferenceEquals(inventory, _equipment.Inventory) || !OpenInDistrict(inventory, _citizen.AssignedDistrict))
            return false;
        // The rack deliberately has no public input, so it cannot appear in
        // ActiveInventoriesWithCapacity. Require the exact live inventory.
        if (inventory.GetComponent<FireBellStation>() is { } bell && ReferenceEquals(inventory, bell.Returns))
            return bell.Operational && (!requireCapacity || inventory.HasUnreservedCapacity(WardenEquipment.Bucket));
        return !requireCapacity || inventory.HasUnreservedCapacity(WardenEquipment.Bucket) &&
            _citizen.AssignedDistrict.GetComponent<DistrictInventoryRegistry>()
                .ActiveInventoriesWithCapacity(WardenEquipment.WaterId).Contains(inventory);
    }
    internal static Vector3[] ReturnAccesses(Inventory inventory)
    {
        var accesses = new List<Accessible>();
        inventory.GetComponents(accesses);
        return accesses.Where(access => access.ValidAccessible && access.UnblockedSingleAccess.HasValue)
            .Select(access => access.UnblockedSingleAccess!.Value).ToArray();
    }
    private bool ExactReturnReservation() => OwnReturnCapacity() && _reserver.StockReservation.Inventory is null;
    private bool OwnReturnCapacity()
    {
        var reservation = _reserver.CapacityReservation;
        return _returnInventory is not null && ReferenceEquals(reservation.Inventory, _returnInventory) &&
            reservation.GoodAmount.GoodId == WardenEquipment.WaterId && reservation.GoodAmount.Amount == 1 &&
            reservation.FixedAmount && !reservation.ConsumeGood;
    }
    private void ReleaseReturnReservation()
    {
        if (OwnReturnCapacity()) _reserver.UnreserveCapacity();
    }
    private ExecutorStatus TickReturn(float hours)
    {
        if (_mortal.Dead || _mortal.ShouldDie) return FinishReturn(dying: true);
        if (_resources.IsIndeterminate) { _movement.RejectRoute(); return ExecutorStatus.Running; }
        if (_returnInventory is null || !ReturnEligible ||
            !ReferenceEquals(_returnBehavior.ReturnDestination, _returnInventory)) return FinishReturn();
        if (_restored)
        {
            _restored = false;
            _movement.Stop();
            // No capacity is held while walking. Re-arbitrate instead of trusting a saved endpoint.
            return FinishReturn();
        }
        _progress.Advance(hours);
        if (_progress.Hours >= 2 || HasReservations ||
            !UsableReturnInventory(_returnInventory, requireCapacity: false) || !_movement.RefreshIfNeeded()) return FinishReturn();
        var status = _movement.Tick(hours);
        if (status == ExecutorStatus.Running) return status;
        if (status == ExecutorStatus.Failure) return FinishReturn();
        if (_returnRoute.Via.HasValue)
        {
            if (!AtWaterPoint(_returnRoute.Current) || !UsableReturnInventory(_returnInventory, requireCapacity: true) ||
                !ReturnAccesses(_returnInventory).Contains(_returnRoute.End)) return FinishReturn();
            _movement.Stop();
            _returnRoute = _returnRoute.Next();
            return LaunchReturnLeg(escaping: false) ? ExecutorStatus.Running : FinishReturn();
        }
        if (!AtReturnStorage(_returnInventory)) return FinishReturn();
        _movement.Stop();
        TryDepositAtArrival(_returnInventory);
        return FinishReturn();
    }
    private void TryDepositAtArrival(Inventory expected)
    {
        bool reserved = false;
        try
        {
            _resources.TransferInventory(() =>
            {
                if (HasReservations || !expected.HasUnreservedCapacity(WardenEquipment.Bucket)) return;
                RequireReturnOwner(expected);
                _reserver.ReserveCapacity(expected, WardenEquipment.Bucket);
                RequireReturnOwner(expected);
                if (!ExactReturnReservation()) throw new InvalidOperationException("Borrowed return reservation changed during admission.");
                reserved = true;
            });
            if (!reserved) return;
            RequireReturnOwner(expected);
#if WILDFIRE_WARDEN_RECOVERY_TRACE
            int before = expected.AmountInStock(WardenEquipment.WaterId);
#endif
            bool delivered = _equipment.TryReturn(expected, _reserver, () =>
            {
                RequireReturnOwner(expected);
                _returnBehavior.Returned();
                _progress.Finish();
            });
#if WILDFIRE_WARDEN_RECOVERY_TRACE
            if (delivered)
                Debug.Log($"wildfire_water_return resident={EntityId} destination={expected.GetComponent<TemplateSpec>().TemplateName} " +
                    $"units={expected.AmountInStock(WardenEquipment.WaterId) - before} before={before} after={expected.AmountInStock(WardenEquipment.WaterId)}");
#endif
        }
        finally
        {
            if (reserved && !_resources.IsIndeterminate) _resources.TransferInventory(ReleaseReturnReservation);
        }
    }
    private void RequireReturnOwner(Inventory expected)
    {
        if (!_manager.IsRunningExecutor<BorrowedDutyExecutor>() || !_returnOnly || Phase != BorrowedDutyPhase.Returning ||
            !_returnBehavior.ReturnAssigned || !ReferenceEquals(_returnBehavior.ReturnDestination, expected) ||
            !ReferenceEquals(_returnInventory, expected) || _mortal.Dead || _mortal.ShouldDie ||
            !_citizen.HasAssignedDistrict || !UsableReturnInventory(expected, requireCapacity: false) ||
            !AtReturnStorage(expected))
            throw new InvalidOperationException("Borrowed return lost its native execution or destination.");
    }
    private ExecutorStatus FinishReturn(bool dying = false)
    {
        try
        {
            _movement.Stop();
            if (!_resources.IsIndeterminate || dying) ClearReturn();
        }
        catch when (dying) { _resources.InvalidateAfterLifecycleFailure(); ClearReturn(); }
        if (!dying && !_resources.IsIndeterminate) _movement.ReleasePause();
        return dying ? ExecutorStatus.Failure : ExecutorStatus.Success;
    }
    private void ClearReturn()
    {
        _resources.WaterReturns.Finish(this);
        _progress.Finish();
        _returnOnly = false;
        _returnInventory = null;
        _returnRoute = default;
        _returnBehavior.Defer();
    }
}
