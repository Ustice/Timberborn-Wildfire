using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

internal sealed record SavedPickup(TimberbornNaturalWaterSource Source, Vector3 Shore);
internal sealed record SavedWaterTrip(FireBellStation Bell, int Cell, Vector3 Approach, bool Rerouted, SavedPickup? Pickup)
{
    internal bool Bypassing { get; init; }
}

public sealed partial class BorrowedDutyExecutor
{
    private static readonly PropertyKey<FireBellStation> BellKey = new("Bell");
    private static readonly PropertyKey<int> FireKey = new("FireCell");
    private static readonly PropertyKey<Vector3> ApproachKey = new("Approach");
    private static readonly PropertyKey<bool> ReroutedKey = new("Rerouted");
    private static readonly PropertyKey<bool> BypassingKey = new("Bypassing");
    private static readonly PropertyKey<TimberbornNaturalWaterSource> IntakeKey = new("Intake");
    private static readonly PropertyKey<Vector3> ShoreKey = new("Shore");
    private SavedWaterTrip? _deliveryOnLoad;

    private bool BeforePickup => Phase is BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit;
    private bool ActiveDelivery => _waterIntent && !_returnOnly && !CancellationRequested &&
        (BeforePickup || Phase is BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication);

    private void SaveDelivery(IObjectSaver state)
    {
        if (!ActiveDelivery) return;
        var plan = _deliveryOnLoad; // A second save can happen before the first owned tick.
        if (_waterTrip is { Bell: { } bell } trip)
        {
            var pickup = BeforePickup && trip.Source is { } source ? new SavedPickup(source, trip.Shore) : null;
            plan = new(bell, trip.FireCell, trip.Approach, trip.Rerouted, pickup) { Bypassing = trip.Bypass.HasValue };
        }
        if (plan is null || !plan.Bell) return;
        if (BeforePickup)
        {
            if (plan.Pickup is not { } pickup || !pickup.Source) return;
            state.Set(IntakeKey, pickup.Source, _references.Of<TimberbornNaturalWaterSource>());
            state.Set(ShoreKey, pickup.Shore);
        }
        state.Set(BellKey, plan.Bell, _references.Of<FireBellStation>());
        state.Set(FireKey, plan.Cell);
        state.Set(ApproachKey, plan.Approach);
        state.Set(ReroutedKey, plan.Rerouted);
        if (plan.Bypassing) state.Set(BypassingKey, true);
    }

    private void LoadDelivery(IObjectLoader state)
    {
        _deliveryOnLoad = null;
        if (!ActiveDelivery || !state.Has(BellKey)) return;
        state.GetObsoletable(BellKey, _references.Of<FireBellStation>(), out var bell);
        if (bell is null) return;
        SavedPickup? pickup = null;
        if (BeforePickup)
        {
            if (!state.Has(IntakeKey)) return;
            state.GetObsoletable(IntakeKey, _references.Of<TimberbornNaturalWaterSource>(), out var source);
            if (source is null) return;
            pickup = new(source, state.Get(ShoreKey));
        }
        _deliveryOnLoad = new(bell, state.Get(FireKey), state.Get(ApproachKey), state.Get(ReroutedKey), pickup)
        {
            Bypassing = Phase == BorrowedDutyPhase.ApproachingFire && state.Has(BypassingKey) && state.Get(BypassingKey)
        };
    }

    // The bell can offer vacant slots before all three native executors
    // receive their first tick. Count the saved trip without moving the worker
    // or touching its inventory. ResumeDelivery still validates every binding.
    internal bool Rejoining => _deliveryOnLoad is not null && ActiveDelivery;

    public void PostInitializeEntity()
    {
        if (_deliveryOnLoad is { Bell: var bell } && bell && ActiveDelivery)
            bell.Mobilization.HoldPlace(this, bell);
    }

    // Only rejoin an owned job. A filled bucket never needs its old shore or another withdrawal.
    private bool ResumeDelivery()
    {
        var plan = _deliveryOnLoad;
        _deliveryOnLoad = null;
        if (plan is null || !NativeExecutionOwned || !ActiveDelivery || !plan.Bell || _donor is null || !_donor ||
            !_returnBehavior.RecoveryReady || _returnBehavior.ReturnDestination is not { } storage || !storage) return false;
        if (BeforePickup)
        {
            if (plan.Pickup is not { } pickup || !_equipment.Inventory.IsEmpty || !_equipment.Inventory.Enabled ||
                (pickup.Shore - _origin).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange ||
                !UsableReturnInventory(storage, requireCapacity: true)) return false;
        }
        else if (!BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory)) return false;
        var donor = _donor.GetComponent<FireBrigadeWorkplace>();
        if (!donor) return false;
        _waterTrip = plan.Bell.Mobilization.ResumeDelivery(this, donor, plan, storage);
        if (_waterTrip is null) return false;
        _waterRoutePending = Phase is BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.ApproachingFire;
        if (_waterRoutePending) _movement.Stop();
        return true;
    }
}
