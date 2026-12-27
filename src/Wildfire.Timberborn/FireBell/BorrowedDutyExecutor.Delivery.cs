using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

internal sealed record SavedWaterTrip(FireBellStation Bell, int Cell, Vector3 Approach, bool Rerouted, BucketPickup? Pickup)
{
    internal DeliveryDetour? Bypass { get; init; }
}

public sealed partial class BorrowedDutyExecutor
{
    private SavedWaterTrip? _deliveryOnLoad;
    private FireBellStation? _returningBell;

    // A recall can be saved before the next worker tick starts the empty walk.
    private bool RecalledPickup => OnWaterTrip && CancellationRequested && _progress.BeforePickup;
    private bool ReturningEmpty => RecalledPickup || OnWaterTrip && Phase == BorrowedDutyPhase.Returning;
    private FireBellStation? TripBell => _waterTrip?.Bell ?? _deliveryOnLoad?.Bell ?? _returningBell;

    // The bell can survey a restored runner before its first worker tick.
    // Once the bucket is full, its source no longer counts against supply.
    internal BucketPickup? PendingPickup => _progress.BeforePickup ? _waterTrip?.Pickup ?? _deliveryOnLoad?.Pickup : null;

    private bool ActiveDelivery => OnWaterTrip && !CancellationRequested && BorrowedDutyProgress.IsDeliveryPhase(Phase);

    // The bell can offer vacant slots before all three native executors
    // receive their first tick. Count the saved trip without moving the worker
    // or touching its inventory. ResumeDelivery still validates every binding.
    internal bool Rejoining => _restored && (ActiveDelivery || ReturningEmpty) && TripBell is not null;

    public void PostInitializeEntity()
    {
        if (Rejoining && TripBell is { } bell && bell)
            bell.Mobilization.HoldPlace(this, bell);
    }

    // Only rejoin an owned job. A filled bucket never needs its old shore or another withdrawal.
    private bool ResumeDelivery()
    {
        var plan = _deliveryOnLoad;
        _deliveryOnLoad = null;
        // The workplace can withdraw consent between loading and water credit.
        if (RecalledPickup) _returningBell ??= plan?.Bell;
        if (plan is null || !NativeExecutionOwned || !ActiveDelivery || !plan.Bell || _donor is null || !_donor ||
            !_returnBehavior.ReturningBucket || !_returnBehavior.RecoveryPrepared) return false;
        var storage = _returnBehavior.ReturnDestination;
        if (_progress.BeforePickup)
        {
            if (plan.Pickup is not { } pickup || !_equipment.Inventory.IsEmpty || !_equipment.Inventory.Enabled ||
                (pickup.Point - _origin).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange) return false;
            // Restore the original pickup. TickPickup and TryCollectPendingWater
            // must still refuse a disabled tank or missing store and walk home.
            if (pickup is TankPickup tank && !ReferenceEquals(tank.Tank, storage)) return false;
        }
        else if (!BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory)) return false;
        var donor = _donor.GetComponent<FireBrigadeWorkplace>();
        if (!donor) return false;
        _waterTrip = plan.Bell.Mobilization.ResumeDelivery(this, donor, plan, storage);
        if (_waterTrip is null) return false;
        _waterRoutePending = _progress.WalkMode() == FireWalkMode.Outbound;
        if (_waterRoutePending) _movement.Stop();
        return true;
    }
}
