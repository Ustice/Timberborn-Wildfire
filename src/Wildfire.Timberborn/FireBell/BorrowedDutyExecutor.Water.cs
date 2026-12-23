using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class BorrowedDutyExecutor : INativeWaterApplicationProducer, INativeNaturalWaterCollector
{
    private const string TargetUnusable = "target_unusable";
    private BorrowedWaterTrip? _waterTrip;
    private bool _waterIntent, _waterRoutePending;
    // Transient receipt for the current trip. A cancelled trip or a deposit never creates one.
    internal Vector3? AppliedAt { get; private set; }
    internal bool CarriesTank => _returnOnly && _returnBehavior.ReturningTank;
    internal bool CarriesBucket => _waterIntent || (_returnOnly && _returnBehavior.ReturnAssigned && !CarriesTank);
    internal BucketDuty CurrentBucketDuty => CarriesBucket && NativeExecutionOwned
        ? BrigadePanel.Duty(Phase, WaterStock) : BucketDuty.None;
    // An independent recovery trip no longer belongs to a lending workplace.
    internal BucketDuty DutyFor(Workplace workplace) =>
        ReferenceEquals(_donor, workplace) && EmployedAt(workplace) && !_entity.Deleted
            ? CurrentBucketDuty : BucketDuty.None;

    internal bool WaterIntent => _waterIntent;
    internal bool TakingBypass => Phase == BorrowedDutyPhase.ApproachingFire &&
        (_waterTrip?.Bypass is not null || _deliveryOnLoad?.Bypass is not null);
    internal string? WaterAbortReason { get; private set; }
    internal float? WaterAbortHours { get; private set; }
    internal BlockedThrow? Turnback => _returnBehavior.Turnback;
    internal int? WaterStock => _equipment?.Inventory?.AmountInStock(WardenEquipment.WaterId);
    internal Vector3Int? PendingIntake => (PendingPickup as ShorePickup)?.Source.Coordinate;
    internal Guid? WaterSourceId => _waterTrip?.Source?.Entity.EntityId;
    internal bool ReturnAssigned => _returnBehavior is not null && _returnBehavior.ReturnAssigned;
    // A bucket can outlive its bell and its active trip. Only the selected
    // worker shows it while waiting. Never add a waiting worker to a crew.
    internal BucketDuty SelectedBucketDuty
    {
        get
        {
            var active = CurrentBucketDuty;
            if (active != BucketDuty.None) return active;
            return ReturnAssigned && !_returnBehavior.ReturningTank && WaterStock == 1
                ? BucketDuty.Holding : BucketDuty.None;
        }
    }

    internal bool RetainedWater => ReturnAssigned && WaterStock > 0;

    internal bool CanReceiveWaterOffer(Workplace donor) =>
        _entity && _entity.Initialized && !_entity.Deleted && Phase == BorrowedDutyPhase.Idle &&
        EmployedAt(donor) && _equipment.Inventory.Enabled && _equipment.Inventory.IsEmpty && Eligibility(donor).CanReceiveOffer;

    internal bool PrepareWaterOffer(Workplace donor)
    {
        if (!CanReceiveWaterOffer(donor)) return false;
        if (!_returnBehavior.RecoveryPrepared) _returnBehavior.PrepareRecovery();
        return true;
    }

    // A busy worker can retain an offer; current native work eligibility is checked only on acceptance.
    internal bool WaterOfferUsable(Workplace donor, BorrowedWaterTrip trip)
    {
        if (!CanReceiveWaterOffer(donor) || !trip.Authorized || !CanFetch(trip) || !trip.TargetUsable(_field) ||
            !trip.FromTank && !ReturnSearch.CanPlanReturn(trip.ReturnInventory)) return false;
        var origin = _navigator.CurrentAccessOrPosition();
        const int range = FireBellStation.ResponseRange;
        return (trip.PickupPoint - origin).sqrMagnitude <= range * range && (trip.Approach - origin).sqrMagnitude <= range * range &&
            _field.SafeRoute(origin, trip.PickupPoint) && _field.SafeRoute(trip.PickupPoint, trip.Approach);
    }

    internal bool TryLaunchWater(Workplace donor, BorrowedWaterTrip trip)
    {
        if (!WaterOfferUsable(donor, trip) || !_returnBehavior.RecoveryPrepared || !CanBorrow(donor)) return false;
        TimberbornOwnedWalker.Verify();
        var origin = _navigator.CurrentAccessOrPosition();
        // The native workplace has not yet transferred executor ownership. Install recovery before any pickup.
        _returnBehavior.BindReturn(trip.ReturnInventory);
        if (!trip.Authorized || !CanBorrow(donor) || !CanFetch(trip) || !trip.TargetUsable(_field) || !_returnBehavior.RecoveryReady ||
            !ReferenceEquals(_returnBehavior.ReturnDestination, trip.ReturnInventory))
        {
            ReleaseEmptyReturn();
            return false;
        }
        _origin = origin; _donor = donor; _waterTrip = trip;
        _waterIntent = true; _waterRoutePending = false; _restored = false;
        AppliedAt = null;
        WaterAbortReason = null;
        WaterAbortHours = null;
        _progress.BeginWater();
        try { if (Launch(trip.PickupPoint)) return true; }
        catch { FinishWater(); throw; }
        FinishWater(); return false;
    }

    // Recheck at pickup and application. Unlike a new recruit, this worker
    // must own the running executor and may already have water.
    private bool CurrentWaterActor(BorrowedWaterTrip trip) =>
        OwnsWaterTrip(trip) && CanContinueWaterDuty() &&
        _returnBehavior.RecoveryReady && ReferenceEquals(_returnBehavior.ReturnDestination, trip.ReturnInventory);

    private bool OwnsWaterTrip(BorrowedWaterTrip trip) =>
        _entity && _entity.Initialized && !_entity.Deleted && _waterIntent && trip.Authorized &&
        ReferenceEquals(_waterTrip, trip) && !_restored && NativeExecutionOwned;

    private bool CanContinueWaterDuty() =>
        !_resources.IsIndeterminate && !_mortal.Dead && !_mortal.ShouldDie && !HasDutyConflict &&
        !_progress.CancellationRequested && _progress.Hours < 2 && _donor is not null && OnDutyAt(_donor) &&
        _citizen.HasAssignedDistrict && _donor.GetComponent<DistrictBuilding>() is { } district &&
        ReferenceEquals(district.District, _citizen.AssignedDistrict);

    private bool AtWaterPoint(Vector3 point) => _field.AtSafeEndpoint(Transform.position, point);
    private bool CanCollect(BorrowedWaterTrip trip) => Phase == BorrowedDutyPhase.AwaitingCredit && CurrentWaterActor(trip) &&
        trip.SourceUsable && trip.TargetUsable(_field) && AtWaterPoint(trip.PickupPoint);
    private void RequirePickupOwner(BorrowedWaterTrip trip)
    {
        if (!CanCollect(trip)) throw new InvalidOperationException("Borrowed water pickup lost its current actor, source or physical arrival.");
    }

    // Called only by the settled native credit boundary through the existing coordinator responder list.
    // Entity bucket ticks run while native water work can be parallel; they never read/debit that buffer here.
    void INativeNaturalWaterCollector.TryCollectPendingWater() => TryCollectPendingWater();
    internal void TryCollectPendingWater()
    {
        // The first settled credit tick can precede the actor tick after load.
        if (_restored && _deliveryOnLoad is not null && Phase == BorrowedDutyPhase.AwaitingCredit &&
            NativeExecutionOwned && _field.Ready && ResumeDelivery()) _restored = false;
        if (_waterTrip is not { Source: { } source } trip || !CanCollect(trip)) return;
        // Match a resumed shore trip. A tank can stop accepting returns on
        // the walk or while the water task is running. Leave settled credit
        // in the intake until a volunteer with a valid destination arrives.
        if (trip.Bell is not null && !ReturnSearch.CanPlanReturn(trip.ReturnInventory))
        {
            AbortWater("return_unavailable");
            return;
        }
        // Check quantity only after pending native credit has posted. An earlier
        // water tick can leave a dry pond with one bucket still on its way.
        if (trip.Bell is not null && !trip.Sources.CanFill(source))
        {
            AbortWater("source_depleted");
            return;
        }
        FillBucket(trip, source);
    }

    private void FillBucket(BorrowedWaterTrip trip, TimberbornNaturalWaterSource source)
    {
        var delivery = AimFrom(trip, trip.PickupPoint) ?? trip;
        _equipment.TryFillFromNaturalSource(source, () => RequirePickupOwner(trip), () =>
        {
            RequirePickupOwner(trip);
            PublishLoad(delivery);
        });
    }

    private void PublishLoad(BorrowedWaterTrip delivery)
    {
        if (!BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory))
            throw new InvalidOperationException("Pickup did not produce exactly one unreserved Water good.");
        _waterTrip = delivery;
        _progress.Loaded();
        _waterRoutePending = true;
        if (!CurrentWaterActor(delivery) || Phase != BorrowedDutyPhase.ApproachingFire)
            throw new InvalidOperationException("Pickup could not publish its loaded phase.");
    }

    private BorrowedWaterTrip? AimFrom(BorrowedWaterTrip trip, Vector3 footing) =>
        trip.Bell is { } bell && bell && bell.Access.Accesses.Count > 0
            ? trip.AimFrom(_field, _origin, bell.Access.Accesses[0], footing, Transform.position)
            : null;

    private BorrowedWaterTrip? ReplaceLostTarget(BorrowedWaterTrip trip)
    {
        if (BeforePickup) return trip.Redirect(_origin, trip.PickupPoint);
        if (Phase == BorrowedDutyPhase.AwaitingApplication)
            return AimFrom(trip, trip.Approach);
        // The field can advance between filling a bucket and starting the
        // walk. A restored loaded trip no longer has a verified pickup site.
        if (Phase != BorrowedDutyPhase.ApproachingFire) return null;
        if (_waterRoutePending && trip.Pickup is not null && AimFrom(trip, trip.PickupPoint) is { } direct)
            return direct;
        return trip.Bell is { } bell && bell && bell.Access.Accesses.Count > 0
            ? trip.KeepApproach(_field, _origin, bell.Access.Accesses[0])
            : null;
    }

    private ExecutorStatus TickWater(float hours)
    {
        if (_resources.IsIndeterminate)
        {
            _movement.RejectRoute();
            return ExecutorStatus.Running;
        }

        // ResumeDelivery consumes the save. Keep its turn until the target has been checked.
        var savedBypass = _deliveryOnLoad?.Bypass;
        if (_restored && !ResumeWaterDuty()) return FinishWater();
        if (_mortal.Dead || _mortal.ShouldDie) return FinishWater();
        _progress.Advance(hours);
        if (Phase == BorrowedDutyPhase.Returning) return TickWaterReturn(hours);

        if (_waterTrip is not { } trip || !CurrentWaterActor(trip)) return AbortWater("actor_ineligible");
        if (!trip.TargetUsable(_field))
        {
            if (ReplaceLostTarget(trip) is not { } next)
                return RerouteOrReturn(trip, TargetUnusable);
            trip = next;
            _waterTrip = trip;
        }
        return BeforePickup ? TickPickup(trip, hours) : TickDelivery(trip, savedBypass, hours);
    }

    private bool ResumeWaterDuty()
    {
        _restored = false;
        if (Phase != BorrowedDutyPhase.Returning) return ResumeDelivery();

        // An empty return only needs a safe walk home. Older saves may still
        // name the recovery tank after a refused pickup. Never release paid water.
        ReleaseEmptyReturn();
        if (_returnBehavior.ReturnAssigned) return false;
        _waterRoutePending = true;
        return true;
    }

    private ExecutorStatus TickPickup(BorrowedWaterTrip trip, float hours)
    {
        if (trip.FromTank)
        {
            if (!TankReady(trip)) return AbortWater("tank_unavailable");
            if (Phase == BorrowedDutyPhase.AwaitingCredit) return CollectTankWater(trip);
        }
        else
        {
            if (!trip.SourceUsable) return AbortWater("source_unusable");
            // Only the settled water callback can fill a bucket at the bank.
            if (Phase == BorrowedDutyPhase.AwaitingCredit)
                return AtWaterPoint(trip.PickupPoint) ? ExecutorStatus.Running : AbortWater("source_arrival_lost");
        }
        return TickWaterRoute(trip, trip.PickupPoint, hours);
    }

    private ExecutorStatus TickDelivery(BorrowedWaterTrip trip, DeliveryDetour? savedBypass, float hours)
    {
        if (!BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory)) return AbortWater("bucket_unavailable");
        if (Phase == BorrowedDutyPhase.AwaitingApplication)
            return AtFire(trip, out _) ? ExecutorStatus.Running : AbortWater("fire_arrival_lost");
        if (savedBypass is { } bend)
        {
            if (trip.ResumeBypass(_field, _origin, Transform.position, bend) is not { } resumed)
                return AbortWater("bypass_closed");
            trip = resumed;
            _waterTrip = trip;
        }
        return TickWaterRoute(trip, trip.NextStop, hours);
    }

    private ExecutorStatus TickWaterRoute(BorrowedWaterTrip trip, Vector3 expected, float hours)
    {
        if (_waterRoutePending)
        {
            _waterRoutePending = false;
            if (Phase == BorrowedDutyPhase.ApproachingFire && AtFire(trip, out _))
            {
                // Still wait for an ordinary, revalidated application receipt.
                _progress.ArriveFire(true);
                return ExecutorStatus.Running;
            }
            if (!Launch(expected)) return RerouteOrReturn(trip, "approach_launch_failed");
        }
        if (!_movement.RefreshIfNeeded()) return RerouteOrReturn(trip, "route_refresh_failed");
        var status = _movement.Tick(hours);
        if (status == ExecutorStatus.Running) return status;
        if (status == ExecutorStatus.Failure) return AbortWater("movement_failed");
        return ArriveAtStop(trip, expected);
    }

    private ExecutorStatus ArriveAtStop(BorrowedWaterTrip trip, Vector3 expected)
    {
        bool arrived = BeforePickup && trip.FromTank ? AtTank(trip) : AtWaterPoint(expected);
        if (!arrived) return AbortWater("arrival_failed");
        _movement.Stop();
        if (trip.Bypass.HasValue)
        {
            _waterTrip = trip.AfterBend();
            _waterRoutePending = true;
        }
        else if (Phase == BorrowedDutyPhase.FetchingWater)
        {
            _progress.ArriveSource(true);
            if (trip.FromTank) return CollectTankWater(trip);
        }
        else
        {
            _progress.ArriveFire(true);
        }
        return ExecutorStatus.Running;
    }

    bool INativeWaterApplicationProducer.TryPrepareApplication(out FireSimChange input, out Action commit) =>
        TryPrepareWaterApplication(out input, out commit);
    internal bool TryPrepareWaterApplication(out FireSimChange input, out Action commit)
    {
        input = default; commit = null!;
        // Fire can step before the beaver's first walking tick after loading.
        // A worker already at the fire need not wait an extra fire interval.
        if (_restored && _deliveryOnLoad is not null && Phase == BorrowedDutyPhase.AwaitingApplication &&
            NativeExecutionOwned && _field.Ready && ResumeDelivery()) _restored = false;
        if (_waterTrip is not { } trip || !CanApply(trip, out _)) return false;
        input = new FireSimChange(trip.FireCell, AddWater: 3);
        commit = PrepareThrow(trip);
        return true;
    }

    private Action PrepareThrow(BorrowedWaterTrip trip) => () =>
    {
        if (!CanApply(trip, out var center)) throw new InvalidOperationException("Borrowed water application lost its current ready owner.");
        _equipment.ConsumeBucket();
        if (!CurrentWaterActor(trip) || Phase != BorrowedDutyPhase.AwaitingApplication || !AtFire(trip, out _) ||
            _equipment.Inventory.Stock.Sum(good => good.Amount) != 0)
            throw new InvalidOperationException("Borrowed water application changed during native consumption.");
        _progress.Applied();
        AppliedAt = center;
        _returnBehavior.Returned(); // Empty equipment no longer needs retained-cargo recovery.
        _waterRoutePending = true;
    };

    private bool CanApply(BorrowedWaterTrip trip, out Vector3 center)
    {
        center = default;
        return Phase == BorrowedDutyPhase.AwaitingApplication && CurrentWaterActor(trip) &&
            AtFire(trip, out center) && BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory);
    }

    private bool AtFire(BorrowedWaterTrip trip, out Vector3 center) =>
        trip.TargetUsable(_field, out center) && !trip.Bypass.HasValue && AtWaterPoint(trip.Approach) &&
        WardenTargetSelector.InReach(center, Transform.position);

    private ExecutorStatus RerouteOrReturn(BorrowedWaterTrip trip, string reason)
    {
        // One alternate walk per loaded trip. A volunteer already waiting
        // to throw may adjust aim in place but cannot start another walk.
        if (Phase != BorrowedDutyPhase.ApproachingFire || !CurrentWaterActor(trip) ||
            !BorrowedDutyBehavior.HasReturnWater(_equipment.Inventory)) return AbortWater(reason);
        var current = _navigator.CurrentAccessOrPosition();
        var alternate = trip.Reroute(_field, _origin, current);
        if (alternate is null) return AbortWater(reason);
        _movement.Stop();
        _waterRoutePending = false;
        _waterTrip = alternate;
        return Launch(alternate.NextStop) ? ExecutorStatus.Running : AbortWater(reason);
    }

    private ExecutorStatus AbortWater(string reason)
    {
        WaterAbortReason = reason;
        WaterAbortHours = _progress.Hours;
        // A carried unit belongs to the independent return behavior. Never revive this application after cancellation.
        if (_equipment.Inventory.Stock.Any(good => good.Amount > 0))
        {
            if (reason == TargetUnusable && _waterTrip is { } trip)
                _returnBehavior.Turnback = BlockedThrow.Inspect(trip, _field);
            return FinishWater();
        }
        ReleaseEmptyReturn();
        _progress.Return(); _waterRoutePending = true;
        return ExecutorStatus.Running;
    }
    private ExecutorStatus TickWaterReturn(float hours)
    {
        // Native arbitration resumes only after this running executor finishes.
        if (_needs.AnyNeedIsInCriticalState() || _progress.Hours >= 2 || !_field.ObservationAvailable) return FinishWater();
        if (_waterRoutePending)
        {
            _waterRoutePending = false;
            _movement.Stop();
            if (!_field.TryRetreat(_navigator.CurrentAccessOrPosition(), new[] { _origin }, out var point) || !Launch(point)) return FinishWater();
        }
        if (!_movement.RefreshIfNeeded()) return FinishWater();
        var status = _movement.Tick(hours);
        return status == ExecutorStatus.Running ? status : FinishWater();
    }
    // A cancelled pickup can leave the water in the intake. Only an actual
    // empty inventory lets us drop the return binding without a deposit.
    private void ReleaseEmptyReturn()
    {
        if (_returnBehavior is { ReturnAssigned: true } && _equipment?.Inventory is { IsEmpty: true })
            _returnBehavior.Returned();
    }

    private ExecutorStatus FinishWater()
    {
        _movement.Stop(); _progress.Finish();
        ReleaseEmptyReturn();
        AppliedAt = null;
        _returningBell = null;
        _waterIntent = false; _waterTrip = null; _waterRoutePending = false;
        _movement.ReleasePause();
        return ExecutorStatus.Success;
    }
}
