using Timberborn.BehaviorSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireBell;

public sealed partial class BorrowedDutyExecutor : INativeWaterApplicationProducer, INativeNaturalWaterCollector
{
    // Water and fire can each run before the first actor tick after a load.
    // Only the callback for the saved phase can consume the plan. If it
    // fails validation, leave the actor to release the job and keep any cargo.
    private void ResumeForTransfer(BorrowedDutyPhase phase)
    {
        if (!_restored || _deliveryOnLoad is null || Phase != phase) return;
        if (!NativeExecutionOwned || !_field.Ready) return;
        if (ResumeDelivery()) _restored = false;
    }

    // Only settled water credit can fill a bucket at the bank. Native water
    // work may still be running during the actor tick that reached the bank.
    void INativeNaturalWaterCollector.TryCollectPendingWater() => TryCollectPendingWater();

    internal void TryCollectPendingWater()
    {
        ResumeForTransfer(BorrowedDutyPhase.AwaitingCredit);
        if (_waterTrip is not { Source: { } source } trip || !CanCollectAtShore(trip)) return;

        // Return space can disappear during the walk or the native water task.
        // Leave settled credit in the intake until a worker can return any surplus.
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
        FillAtShore(trip, source);
    }

    private bool CanCollectAtShore(BorrowedWaterTrip trip) =>
        IsWaitingForPickup(trip) && trip.SourceUsable && trip.TargetUsable(_field) && AtWaterPoint(trip.PickupPoint);

    private void RequireShorePickup(BorrowedWaterTrip trip)
    {
        if (!CanCollectAtShore(trip))
            throw new InvalidOperationException("Borrowed water pickup lost its current actor, source or physical arrival.");
    }

    private void FillAtShore(BorrowedWaterTrip trip, TimberbornNaturalWaterSource source)
    {
        var delivery = AimAtPickup(trip);
        _equipment.TryFillFromNaturalSource(source, () => RequireShorePickup(trip), () =>
        {
            RequireShorePickup(trip);
            PublishLoad(delivery);
        });
    }

    // Tank pickup runs on the worker tick and transfers existing stock.
    private ExecutorStatus CollectTankWater(BorrowedWaterTrip trip)
    {
        bool CanDraw() => IsWaitingForPickup(trip) && TankReady(trip) && AtTank(trip) && trip.TargetUsable(_field);
        if (trip.Pickup is not TankPickup pickup || !CanDraw() || !_field.SafeRoute(trip.PickupPoint, trip.Approach))
            return AbortWater("tank_route_closed");
        var delivery = AimAtPickup(trip);
        return _equipment.TryFillFromTank(pickup.Tank, CanDraw, () => PublishLoad(delivery))
            ? ExecutorStatus.Running : AbortWater("tank_reserve");
    }

    private bool IsWaitingForPickup(BorrowedWaterTrip trip) =>
        Phase == BorrowedDutyPhase.AwaitingCredit && CurrentWaterActor(trip);

    private BorrowedWaterTrip AimAtPickup(BorrowedWaterTrip trip) =>
        AimFrom(trip, trip.PickupPoint) ?? trip;

    // Both sources publish the loaded trip inside the inventory transaction.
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

    bool INativeWaterApplicationProducer.TryPrepareApplication(out FireSimChange input, out Action commit) =>
        TryPrepareWaterApplication(out input, out commit);

    internal bool TryPrepareWaterApplication(out FireSimChange input, out Action commit)
    {
        input = default;
        commit = null!;
        ResumeForTransfer(BorrowedDutyPhase.AwaitingApplication);
        if (_waterTrip is not { } trip || !CanApply(trip, out _)) return false;
        input = new FireSimChange(trip.FireCell, AddWater: 3);
        commit = PrepareThrow(trip);
        return true;
    }

    private Action PrepareThrow(BorrowedWaterTrip trip) => () =>
    {
        if (!CanApply(trip, out var center))
            throw new InvalidOperationException("Borrowed water application lost its current ready owner.");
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
}
