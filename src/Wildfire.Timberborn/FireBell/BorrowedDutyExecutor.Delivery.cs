using Timberborn.Persistence;
using Timberborn.InventorySystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

internal abstract record SavedPickup(Vector3 Point);
internal sealed record SavedIntake(TimberbornNaturalWaterSource Source, Vector3 Point) : SavedPickup(Point);
internal sealed record SavedTank(Inventory Tank, Vector3 Point) : SavedPickup(Point);
internal sealed record SavedWaterTrip(FireBellStation Bell, int Cell, Vector3 Approach, bool Rerouted, SavedPickup? Pickup)
{
    internal DeliveryDetour? Bypass { get; init; }
}

public sealed partial class BorrowedDutyExecutor
{
    private static readonly PropertyKey<FireBellStation> BellKey = new("Bell");
    private static readonly PropertyKey<int> FireKey = new("FireCell");
    private static readonly PropertyKey<Vector3> ApproachKey = new("Approach");
    private static readonly PropertyKey<bool> ReroutedKey = new("Rerouted");
    private static readonly PropertyKey<Vector3> FirstBendKey = new("FirstBend");
    private static readonly PropertyKey<Vector3> SecondBendKey = new("SecondBend");
    private static readonly PropertyKey<TimberbornNaturalWaterSource> IntakeKey = new("Intake");
    private static readonly PropertyKey<Vector3> ShoreKey = new("Shore");
    private static readonly PropertyKey<Inventory> TankKey = new("BackupTank");
    private static readonly PropertyKey<Vector3> TankAccessKey = new("TankAccess");
    private static readonly PropertyKey<FireBellStation> ReturningBellKey = new("ReturningBell");
    private SavedWaterTrip? _deliveryOnLoad;
    private FireBellStation? _returningBell;

    private bool WalkingHome => _waterIntent && !_returnOnly && Phase == BorrowedDutyPhase.Returning;
    private bool BeforePickup => Phase is BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit;
    private bool ActiveDelivery => _waterIntent && !_returnOnly && !CancellationRequested &&
        (BeforePickup || Phase is BorrowedDutyPhase.ApproachingFire or BorrowedDutyPhase.AwaitingApplication);

    private void SaveDelivery(IObjectSaver state)
    {
        // An empty walk home still occupies a crew slot. Store just its
        // bell, never a spent target, pickup or recovery destination.
        if (WalkingHome && (_waterTrip?.Bell ?? _returningBell) is { } station && station)
            state.Set(ReturningBellKey, station, _references.Of<FireBellStation>());
        if (!ActiveDelivery) return;
        var plan = _deliveryOnLoad; // A second save can happen before the first owned tick.
        if (_waterTrip is { Bell: { } bell } trip)
        {
            SavedPickup? pickup = null;
            if (BeforePickup)
            {
                if (trip.FromTank) pickup = new SavedTank(trip.ReturnInventory, trip.PickupPoint);
                else if (trip.Source is { } source) pickup = new SavedIntake(source, trip.PickupPoint);
            }
            plan = new(bell, trip.FireCell, trip.Approach, trip.Rerouted, pickup) { Bypass = trip.Bypass };
        }
        if (plan is null || !plan.Bell) return;
        if (BeforePickup)
        {
            if (plan.Pickup is SavedTank tank && tank.Tank)
            {
                state.Set(TankKey, tank.Tank, _references.Of<Inventory>());
                state.Set(TankAccessKey, tank.Point);
            }
            else if (plan.Pickup is SavedIntake intake && intake.Source)
            {
                state.Set(IntakeKey, intake.Source, _references.Of<TimberbornNaturalWaterSource>());
                state.Set(ShoreKey, intake.Point);
            }
            else return;
        }
        state.Set(BellKey, plan.Bell, _references.Of<FireBellStation>());
        state.Set(FireKey, plan.Cell);
        state.Set(ApproachKey, plan.Approach);
        state.Set(ReroutedKey, plan.Rerouted);
        if (plan.Bypass is not { } bend) return;
        state.Set(FirstBendKey, bend.First);
        if (bend.Second is { } second) state.Set(SecondBendKey, second);
    }

    private void LoadDelivery(IObjectLoader state)
    {
        _deliveryOnLoad = null;
        _returningBell = null;
        if (WalkingHome && state.Has(ReturningBellKey))
            state.GetObsoletable(ReturningBellKey, _references.Of<FireBellStation>(), out _returningBell);
        if (!ActiveDelivery || !state.Has(BellKey)) return;
        state.GetObsoletable(BellKey, _references.Of<FireBellStation>(), out var bell);
        if (bell is null) return;
        SavedPickup? pickup = null;
        if (BeforePickup)
        {
            if (state.Has(TankKey) == state.Has(IntakeKey)) return;
            if (state.Has(TankKey))
            {
                state.GetObsoletable(TankKey, _references.Of<Inventory>(), out var tank);
                if (tank is null || !state.Has(TankAccessKey)) return;
                pickup = new SavedTank(tank, state.Get(TankAccessKey));
            }
            else
            {
                state.GetObsoletable(IntakeKey, _references.Of<TimberbornNaturalWaterSource>(), out var source);
                if (source is null) return;
                pickup = new SavedIntake(source, state.Get(ShoreKey));
            }
        }
        var plan = new SavedWaterTrip(bell, state.Get(FireKey), state.Get(ApproachKey), state.Get(ReroutedKey), pickup);
        if (Phase == BorrowedDutyPhase.ApproachingFire && plan.Rerouted && state.Has(FirstBendKey))
        {
            Vector3? second = state.Has(SecondBendKey) ? state.Get(SecondBendKey) : null;
            plan = plan with { Bypass = new DeliveryDetour(state.Get(FirstBendKey), second) };
        }
        _deliveryOnLoad = plan;
    }

    // The bell can offer vacant slots before all three native executors
    // receive their first tick. Count the saved trip without moving the worker
    // or touching its inventory. ResumeDelivery still validates every binding.
    internal bool Rejoining => _restored && WalkingHome && _returningBell is not null ||
        _deliveryOnLoad is not null && ActiveDelivery;

    public void PostInitializeEntity()
    {
        if (_returningBell is { } station && station && WalkingHome)
            station.Mobilization.HoldPlace(this, station);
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
                (pickup.Point - _origin).sqrMagnitude > FireBellStation.ResponseRange * FireBellStation.ResponseRange) return false;
            // A closed return store does not invalidate a walk to shore. As in
            // uninterrupted play, TryCollectPendingWater checks it before any
            // debit and sends the empty worker home if the store still refuses.
            if (pickup is SavedTank tank && (!ReferenceEquals(tank.Tank, storage) || !plan.Bell.AllowTankWater ||
                !UsableReturnInventory(storage, requireCapacity: false))) return false;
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
