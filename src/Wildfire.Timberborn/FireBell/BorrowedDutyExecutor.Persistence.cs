using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class BorrowedDutyExecutor
{
    private static readonly ComponentKey Key = new("Wildfire.BorrowedDutyExecutor");
    private static readonly PropertyKey<int> VersionKey = new("Version");
    private static readonly PropertyKey<Inventory> ReturnInventoryKey = new("ReturnInventory");
    private static readonly PropertyKey<bool> WaterIntentKey = new("WaterSortie");
    private static readonly PropertyKey<bool> ReturnOnlyKey = new("ReturnOnly");
    private static readonly PropertyKey<int> PhaseKey = new("Phase");
    private static readonly PropertyKey<float> HoursKey = new("Hours");
    private static readonly PropertyKey<bool> CancelKey = new("Cancel");
    private static readonly PropertyKey<Workplace> DonorKey = new("Donor");
    private static readonly PropertyKey<Vector3> OriginKey = new("Origin");
    private static readonly PropertyKey<Vector3> PointKey = new("Point");
    private static readonly PropertyKey<Vector3> DestinationKey = new("Destination");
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

    public void Save(IEntitySaver saver)
    {
        if (_waterDuty != WaterDuty.None) _resources.ThrowIfSaveUnsafe();
        var state = saver.GetComponent(Key);
        state.Set(VersionKey, 3);
        SaveDelivery(state);
        state.Set(WaterIntentKey, OnWaterTrip);
        state.Set(ReturnOnlyKey, RecoveringWater);
        if (RecoveringWater && _returnInventory is not null && _returnInventory)
            state.Set(ReturnInventoryKey, _returnInventory, _references.Of<Inventory>());
        state.Set(PhaseKey, (int)Phase);
        state.Set(HoursKey, ElapsedHours);
        state.Set(CancelKey, CancellationRequested);
        if (_donor is not null && _donor) state.Set(DonorKey, _donor, _references.Of<Workplace>());
        state.Set(OriginKey, _origin);
        state.Set(PointKey, _point);
        state.Set(DestinationKey, _destination);
    }

    public void Load(IEntityLoader loader)
    {
        var state = loader.GetComponent(Key);
        bool versioned = state.Has(VersionKey);
        int version = versioned ? state.Get(VersionKey) : 1;
        if (versioned && version is not (2 or 3))
            throw new InvalidOperationException("Unsupported borrowed executor version.");
        RestoreDuty(state.Get(PhaseKey), state.Get(HoursKey), state.Get(CancelKey),
            waterSortie: version >= 3 && state.Get(WaterIntentKey),
            returnOnly: version >= 2 && state.Get(ReturnOnlyKey));
        _waterTrip = null;
        _waterRoutePending = false;
        _returnInventory = null;
        _returnRoute = default;
        if (RecoveringWater && state.Has(ReturnInventoryKey))
            state.GetObsoletable(ReturnInventoryKey, _references.Of<Inventory>(), out _returnInventory);
        if (state.Has(DonorKey)) state.GetObsoletable(DonorKey, _references.Of<Workplace>(), out _donor);
        _origin = state.Get(OriginKey);
        _point = state.Get(PointKey);
        _destination = state.Get(DestinationKey);
        LoadDelivery(state);
        _restored = Phase != BorrowedDutyPhase.Idle;
        // No movement or employment changes during Load; the first owned Tick replans.
    }

    // Keep the two historical flags at the save boundary. An older point
    // walk must never acquire a bucket by loading a newer phase number.
    internal void RestoreDuty(int phase, float hours, bool cancel, bool waterSortie, bool returnOnly)
    {
        var savedPhase = (BorrowedDutyPhase)phase;
        var duty = (waterSortie, returnOnly) switch
        {
            (false, false) when savedPhase is BorrowedDutyPhase.Idle or BorrowedDutyPhase.Outbound or
                BorrowedDutyPhase.AtPoint or BorrowedDutyPhase.Returning => WaterDuty.None,
            (true, false) when savedPhase == BorrowedDutyPhase.Returning ||
                BorrowedDutyProgress.IsDeliveryPhase(savedPhase) => WaterDuty.Brigade,
            (false, true) when savedPhase == BorrowedDutyPhase.Returning => WaterDuty.Recovery,
            _ => throw new InvalidOperationException("Saved borrowed duty does not match its phase.")
        };
        _progress.Restore(phase, hours, cancel);
        _waterDuty = duty;
    }

    private void SaveDelivery(IObjectSaver state)
    {
        // An empty walk home still occupies a crew slot. Store just its
        // bell, never a spent target, pickup or recovery destination.
        if (WalkingHome && (_waterTrip?.Bell ?? _returningBell) is { } station && station)
            state.Set(ReturningBellKey, station, _references.Of<FireBellStation>());
        if (!ActiveDelivery) return;
        var plan = _deliveryOnLoad; // A second save can happen before the first owned tick.
        if (_waterTrip is { Bell: { } bell } trip)
            plan = new(bell, trip.FireCell, trip.Approach, trip.Rerouted, PendingPickup) { Bypass = trip.Bypass };
        if (plan is null || !plan.Bell) return;
        if (_progress.BeforePickup)
        {
            if (plan.Pickup is TankPickup tank && tank.Tank)
            {
                state.Set(TankKey, tank.Tank, _references.Of<Inventory>());
                state.Set(TankAccessKey, tank.Point);
            }
            else if (plan.Pickup is ShorePickup intake && intake.Source)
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
        BucketPickup? pickup = null;
        if (_progress.BeforePickup)
        {
            if (state.Has(TankKey) == state.Has(IntakeKey)) return;
            if (state.Has(TankKey))
            {
                state.GetObsoletable(TankKey, _references.Of<Inventory>(), out var tank);
                if (tank is null || !state.Has(TankAccessKey)) return;
                pickup = new TankPickup(tank, state.Get(TankAccessKey));
            }
            else
            {
                state.GetObsoletable(IntakeKey, _references.Of<TimberbornNaturalWaterSource>(), out var source);
                if (source is null) return;
                pickup = new ShorePickup(source, state.Get(ShoreKey));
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
}
