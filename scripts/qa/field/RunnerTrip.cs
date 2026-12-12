#if RUNNER_DRILL
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Research;

public sealed partial class RunnerTrip(INavigationService navigation, global::Timberborn.WorldPersistence.ReferenceSerializer references) : BaseComponent, IExecutor
{
    private static readonly GoodAmount Unit=new("Water",1);
    private RunnerDuty order;
    private WalkToPositionExecutor walk;
    private GoodCarrier hands;
    private Vector3 destination;
    private enum Leg { Fetch, WaitAtTap, Deliver, Waypoint, Holding, Refill, Return }
    private int pickup, retry;
    private bool replanned;
    private TimberbornOwnedWalker movement;
    private GoodReserver reservations;
    private Inventory storage;
    private Vector3 returnTap;
    private Walker walker;
    private Leg leg;
    internal bool Free => !GetComponent<GoodCarrier>().IsCarrying &&
        !GetComponent<GoodReserver>().HasReservedStock && !GetComponent<GoodReserver>().HasReservedCapacity;

    internal RunnerPlan Choose(RunnerDuty offer) =>
        offer.Routes.Choose(navigation,GetComponent<Navigator>().CurrentAccessOrPosition(),offer.Home,offer.Ignition,offer.Reserve);

    internal bool Start(RunnerDuty offer)
    {
        BindTrip(offer);
        if (Launch(Leg.Fetch,order.Plan.Tap)) return true;
        order=null;
        return false;
    }

    private void BindTrip(RunnerDuty offer)
    {
        order=offer;
        replanned=false;
        walk=GetComponent<WalkToPositionExecutor>();
        hands=GetComponent<GoodCarrier>();
        reservations=GetComponent<GoodReserver>();
        walker=GetComponent<Walker>();
        movement=new TimberbornOwnedWalker(walker,GetComponent<WalkerMover>());
    }

    private bool Launch(Leg next,Vector3 point)
    {
        leg=next;
        destination=point;
        var status=walk.Launch(point);
        Debug.Log($"RUNNER walk {order.Step} {leg} {status} from={Transform.position}");
        return status!=ExecutorStatus.Failure;
    }

    public ExecutorStatus Tick(float hours)
    {
        if (!GetComponent<BehaviorManager>().IsRunningExecutor<RunnerTrip>())
            throw new InvalidOperationException("Trip does not own movement");
        if (!order.Detached && (!ResponseWorkplace.Available(order.Donor) ||
            GetComponent<Worker>().Workplace!=order.Donor))
        {
            // A paused workplace dismisses its workers but leaves an active
            // executor running. Latch the cancellation even if it reopens.
            order.Detached=true;
            Debug.Log($"RUNNER detached {order.Step} loaded={order.Loaded}");
            if (order.Loaded && leg==Leg.Deliver) return TurnBack("workplace");
        }
        if (order.Detached && !order.Loaded) return ReleaseDuty();
        // The bucket already exists. A missing pickup tank does not cancel
        // a safe pour, but it must not keep a slot until the tank reopens.
        if (leg==Leg.Deliver && OwnsSlot() && !order.Routes.IsSource(storage)) ReleaseSlot();
        if (leg==Leg.Deliver && RecallReason() is string reason)
            return TurnBack(reason);
        if (order.Loaded && (leg is Leg.Waypoint or Leg.Refill) && !ValidSlot())
            return ResumeReturn();
        if (leg==Leg.Holding) return order.Step<retry ? ExecutorStatus.Running : ResumeReturn();
        if ((leg is Leg.Waypoint or Leg.Refill or Leg.Return) && !PathClear())
            return ResumeReturn();
        if ((leg is Leg.Fetch or Leg.WaitAtTap) && (!order.Routes.IsSource(order.Plan.Source) || !PathClear()))
            return Reconsider();
        if (leg==Leg.WaitAtTap && order.Step<order.EarliestPickup) return ExecutorStatus.Running;
        var status=leg==Leg.WaitAtTap ? ExecutorStatus.Success : walk.Tick(hours);
        if (status==ExecutorStatus.Running) return status;
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        if (status==ExecutorStatus.Failure || !navigation.InStoppingProximity(current,destination))
        {
            if (leg==Leg.Deliver) return TurnBack("blocked");
            if (leg is Leg.Waypoint or Leg.Refill or Leg.Return) return ResumeReturn();
            return Reconsider();
        }
        if (leg==Leg.Fetch && order.Step<order.EarliestPickup)
        {
            leg=Leg.WaitAtTap;
            order.Activity=$"Waiting at the tank until {order.EarliestPickup*.15f:0} s";
            Debug.Log($"RUNNER waiting {order.Step} until={order.EarliestPickup}");
            return ExecutorStatus.Running;
        }
        if (leg is Leg.Fetch or Leg.WaitAtTap) return Fetch(current);
        if (leg==Leg.Waypoint) return ResumeReturn();
        if (leg==Leg.Refill) return Refill();
        if (leg==Leg.Deliver) return Pour(current);
        if (!Free || GetComponent<Worker>().Workplace!=order.Donor)
            throw new InvalidDataException("Wrong donor or cargo after trip");
        order.Complete=true;
        order.Activity="Worker back at the flag";
        Debug.Log($"RUNNER home {order.Step}");
        return ExecutorStatus.Success;
    }

    private ExecutorStatus ReleaseDuty()
    {
        if (!Free) throw new InvalidDataException("Outstanding cargo after release");
        movement.Stop();
        movement.ReleasePause();
        order.Complete=true;
        order.Activity=order.Paid==0 ? "Fire duty ended   /   no water spent" : "Fire duty ended";
        Debug.Log($"RUNNER released {order.Step}");
        order=null;
        return ExecutorStatus.Success;
    }

    // The first choice can go stale between the work decision and the tap.
    // Try one fresh route from here. If conditions change again, free the
    // worker for ordinary jobs instead of chasing a moving stock balance.
    private ExecutorStatus Reconsider()
    {
        if (!Free) throw new InvalidDataException("Unexpected cargo before pickup");
        movement.Stop();
        movement.ReleasePause();
        if (!replanned && order.Routes.StillBurning(order.Ignition))
        {
            replanned=true;
            var replacement=Choose(order);
            if (replacement!=null)
            {
                order.Plan=replacement;
                order.Activity="Trying another water route";
                if (Launch(Leg.Fetch,replacement.Tap)) return ExecutorStatus.Running;
            }
        }
        order.Receipt="No water taken";
        Debug.Log($"RUNNER cancelled {order.Step} empty=True");
        return ResumeReturn();
    }

    private ExecutorStatus Fetch(Vector3 current)
    {
        var tank=order.Plan.Source;
        var free=order.Routes.IsSource(tank) ? tank.UnreservedAmountInStock("Water") : 0;
        if (!Free || !order.Reserve.CanRelease(free,1) || !order.Routes.StillBurning(order.Ignition) ||
            !order.Routes.Distance(navigation,current,order.Plan.Stand).HasValue)
        {
            Debug.Log($"RUNNER refused {order.Step} free={free}");
            return Reconsider();
        }
        int before=tank.AmountInStock("Water");
        tank.TakeExisting(Unit);
        // Hold the vacated slot while the worker is away. Never refund
        // remotely, and let another hauler fill it once the water is used.
        storage=tank;
        returnTap=order.Plan.Tap;
        reservations.ReserveCapacity(tank,Unit);
        pickup=order.Step;
        hands.PutGoodsInHands(new CarriedGood(Unit,CarriedGoodType.Available));
        order.Paid=1;
        order.Loaded=true;
        order.Activity="Carrying water to the fire";
        order.Receipt=$"Pickup   {before} to {before-1}     /     reserve {order.Reserve.Protected}";
        Debug.Log($"RUNNER pickup {order.Step} stock={before} free={free} after={tank.AmountInStock("Water")} slow={hands.IsMovementSlowed}");
        return Launch(Leg.Deliver,order.Plan.Stand) ? ExecutorStatus.Running : TurnBack("blocked");
    }

    private ExecutorStatus Pour(Vector3 current)
    {
        ReleaseSlot();
        hands.EmptyHands();
        order.Water.AddCleanWater(order.Tree,.2f);
        order.Loaded=false;
        order.Activity="Poured one bucket   /   returning";
        Debug.Log($"RUNNER poured {order.Step} at={current} tile={order.Ignition} volume=0.2");
        return ResumeReturn();
    }

    private string RecallReason()
    {
        if (order.Recall && order.Step-pickup>=48) return "drill";
        if (!order.Routes.StillBurning(order.Ignition)) return "out";
        return PathClear() ? null : "flame";
    }

    private bool PathClear()
    {
        var previous=Transform.position;
        foreach (var corner in walker.PathCorners)
        {
            if (!order.Routes.Clear(previous,corner.Position)) return false;
            previous=corner.Position;
        }
        return order.Routes.Clear(previous,destination);
    }

    private ExecutorStatus TurnBack(string reason)
    {
        if (reason=="flame") order.Retreated=true;
        if (reason=="out") order.TargetOut=true;
        Debug.Log($"RUNNER recall {order.Step} reason={reason}");
        return ResumeReturn();
    }

    private ExecutorStatus ResumeReturn()
    {
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        if (order.Loaded && !ValidSlot())
        {
            ReleaseSlot();
            storage=null;
            if (order.Routes.FindStorage(navigation,current,Unit) is not { } replacement)
                return WaitForRoute("Waiting for space in a water tank",20);
            (storage,returnTap)=replacement;
            reservations.ReserveCapacity(storage,Unit);
            Debug.Log($"RUNNER reroute {order.Step} tap={returnTap}");
        }
        var end=order.Loaded ? returnTap : order.Home;
        var route=order.Routes.ReturnPoint(navigation,current,end,order.Step);
        if (route is Vector3 point)
        {
            var next=point!=end ? Leg.Waypoint : order.Loaded ? Leg.Refill : Leg.Return;
            if (Launch(next,point) && PathClear())
            {
                if (next==Leg.Waypoint) order.Activity="Going around the fire";
                else if (next==Leg.Refill && storage!=order.Plan.Source) order.Activity="Taking water to another tank";
                else if (next==Leg.Refill) order.Activity=order.Detached ? "Flag paused   /   returning water" : "Taking unused water back";
                else order.Activity="Returning to the flag";
                return ExecutorStatus.Running;
            }
        }

        return order.Routes.Searching ? WaitForRoute("Looking for a way around",4)
            : WaitForRoute("Waiting for a clear path",20);
    }

    private ExecutorStatus WaitForRoute(string reason,int delay)
    {
        // Cancel the installed walk before the late mover advances.
        order.Activity=reason;
        if (leg!=Leg.Holding)
        {
            movement.Stop();
            movement.ReleasePause();
            leg=Leg.Holding;
            Debug.Log($"RUNNER hold {order.Step}");
        }
        retry=order.Step+delay;
        return ExecutorStatus.Running;
    }

    private bool OwnsSlot()
    {
        var hold=reservations.CapacityReservation;
        // HasReservedCapacity becomes false as soon as the tank is disabled,
        // even though the worker still owns the recorded slot.
        return hold.Inventory is not null && ReferenceEquals(hold.Inventory,storage) &&
            hold.GoodAmount.Equals(Unit) && hold.FixedAmount && !hold.ConsumeGood;
    }

    private bool ValidSlot() => OwnsSlot() && order.Routes.CanStore(storage);

    private void RequireBucket()
    {
        if (!hands.IsCarrying || !hands.CarriedGood.GoodAmount.Equals(Unit) ||
            reservations.StockReservation.Inventory is not null ||
            (reservations.CapacityReservation.Inventory is not null && !OwnsSlot()))
            throw new InvalidDataException("Unexpected runner cargo or reservation");
    }

    private void ReleaseSlot()
    {
        RequireBucket();
        if (!OwnsSlot()) return;
        reservations.UnreserveCapacity();
    }

    private ExecutorStatus Refill()
    {
        if (!ValidSlot()) return ResumeReturn();
        var tank=storage;
        int before=tank.AmountInStock("Water");
        ReleaseSlot();
        tank.GiveExisting(Unit);
        hands.EmptyHands();
        order.Loaded=false;
        order.Paid=0;
        order.Activity="Water returned to storage";
        order.Receipt="No water spent";
        Debug.Log($"RUNNER refund {order.Step} stock={before} after={tank.AmountInStock("Water")}");
        return order.Detached ? ReleaseDuty() : ResumeReturn();
    }
}
#endif
