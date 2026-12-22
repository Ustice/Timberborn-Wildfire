using Timberborn.BehaviorSystem;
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

    private BucketReturnSearch ReturnSearch => new(_citizen, _equipment, _field, _roster);

    internal Inventory? FindReturnInventory(Vector3 origin, FireBellStation bell) =>
        ReturnSearch.FindForTrip(origin, bell);

    internal bool TryRecoverWater()
    {
        if (!string.IsNullOrEmpty(_manager.RunningExecutor.Name) || !ReturnEligible || HasReservations) return false;
        var previous = _returnBehavior.ReturnDestination;
        var plan = ReturnSearch.PlanRecovery(ResponseOrigin, previous, _returnBehavior.ReturningTank, _resources.WaterReturns);
        if (plan is not (var inventory, var route)) return false;
        if (!ReferenceEquals(inventory, previous) && !_returnBehavior.TryReplaceReturnDestination(previous, inventory))
            return false;
        return TryLaunchReturn(inventory, route);
    }

    private bool TryLaunchReturn(Inventory inventory, DeliveryRoute route)
    {
        if (!string.IsNullOrEmpty(_manager.RunningExecutor.Name) || !ReturnEligible || HasReservations ||
            !ReferenceEquals(inventory, _returnBehavior.ReturnDestination) ||
            !ReturnSearch.CanReceiveNow(inventory) || !BrigadeStorage.Entrances(inventory).Contains(route.End))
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
        _returnRoute.IsFinalAccess(BrigadeStorage.Entrances(inventory)) && _field.AtSafeEndpoint(ResponseOrigin, _returnRoute.End);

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
            !ReturnSearch.IsOpen(_returnInventory) || !_movement.RefreshIfNeeded()) return FinishReturn();
        var status = _movement.Tick(hours);
        if (status == ExecutorStatus.Running) return status;
        if (status == ExecutorStatus.Failure) return FinishReturn();
        if (_returnRoute.Via.HasValue)
        {
            if (!AtWaterPoint(_returnRoute.Current) || !ReturnSearch.CanReceiveNow(_returnInventory) ||
                !BrigadeStorage.Entrances(_returnInventory).Contains(_returnRoute.End)) return FinishReturn();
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
            !_citizen.HasAssignedDistrict || !ReturnSearch.IsOpen(expected) ||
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
