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
    private TimberbornOwnedWalker movement;
    private GoodReserver reservations;
    private Walker walker;
    private Leg leg;
    internal bool Free => !GetComponent<GoodCarrier>().IsCarrying &&
        !GetComponent<GoodReserver>().HasReservedStock && !GetComponent<GoodReserver>().HasReservedCapacity;

    internal RunnerPlan Choose(RunnerDuty offer) =>
        offer.Routes.Choose(navigation,GetComponent<Navigator>().CurrentAccessOrPosition(),offer.Home,offer.Ignition);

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
        if (!order.Detached && (!order.Donor || !order.Donor.Enabled ||
            GetComponent<Worker>().Workplace!=order.Donor))
        {
            // A paused workplace dismisses its workers but leaves an active
            // executor running. Latch the cancellation even if it reopens.
            order.Detached=true;
            Debug.Log($"RUNNER detached {order.Step} loaded={order.Loaded}");
            if (order.Loaded && leg==Leg.Deliver) return TurnBack("workplace");
        }
        if (order.Detached && !order.Loaded) return ReleaseDuty();
        if (leg==Leg.Deliver && RecallReason() is string reason)
            return TurnBack(reason);
        if (leg==Leg.Holding) return order.Step<retry ? ExecutorStatus.Running : ResumeReturn();
        if ((leg is Leg.Waypoint or Leg.Refill or Leg.Return) && !PathClear())
            return ResumeReturn();
        if (leg==Leg.WaitAtTap && order.Step<order.EarliestPickup) return ExecutorStatus.Running;
        var status=leg==Leg.WaitAtTap ? ExecutorStatus.Success : walk.Tick(hours);
        if (status==ExecutorStatus.Running) return status;
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        if (status==ExecutorStatus.Failure || !navigation.InStoppingProximity(current,destination))
        {
            if (leg==Leg.Deliver) return TurnBack("blocked");
            if (leg is Leg.Waypoint or Leg.Refill or Leg.Return) return ResumeReturn();
            throw new InvalidDataException($"Runner failed {leg} at {current}");
        }
        if (leg==Leg.Fetch && order.Step<order.EarliestPickup)
        {
            leg=Leg.WaitAtTap;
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

    private ExecutorStatus Fetch(Vector3 current)
    {
        var tank=order.Plan.Source;
        var free=order.Routes.IsSource(tank) ? tank.UnreservedAmountInStock("Water") : 0;
        if (!Free || !order.Reserve.CanRelease(free,1) || !order.Routes.StillBurning(order.Ignition) ||
            !order.Routes.Distance(navigation,current,order.Plan.Stand).HasValue)
        {
            order.Activity="No water taken";
            order.Allow=false;
            Debug.Log($"RUNNER refused {order.Step} free={free}");
            return ExecutorStatus.Failure;
        }
        int before=tank.AmountInStock("Water");
        tank.TakeExisting(Unit);
        // Hold the vacated slot while the worker is away. Never refund
        // remotely, and let another hauler fill it once the water is used.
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
        Debug.Log($"RUNNER recall {order.Step} reason={reason}");
        return ResumeReturn();
    }

    private ExecutorStatus ResumeReturn()
    {
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        var end=order.Loaded ? order.Plan.Tap : order.Home;
        var route=order.Routes.ReturnPoint(navigation,current,end,order.Step);
        if (route is Vector3 point)
        {
            var next=point!=end ? Leg.Waypoint : order.Loaded ? Leg.Refill : Leg.Return;
            if (Launch(next,point) && PathClear())
            {
                if (next==Leg.Waypoint) order.Activity="Going around the fire";
                else if (next==Leg.Refill) order.Activity=order.Detached ? "Flag paused   /   returning water" : "Taking unused water back";
                else order.Activity="Returning to the flag";
                return ExecutorStatus.Running;
            }
        }

        // No validated path. Stop the installed walk before the late mover
        // advances. Preserve both the bucket and its return reservation.
        if (leg!=Leg.Holding)
        {
            movement.Stop();
            movement.ReleasePause();
            leg=Leg.Holding;
            order.Activity=order.Routes.Searching ? "Looking for a way around" : "Waiting for a clear path";
            Debug.Log($"RUNNER hold {order.Step}");
        }
        retry=order.Step+(order.Routes.Searching ? 4 : 20);
        return ExecutorStatus.Running;
    }

    private void RequireBucket()
    {
        var hold=reservations.CapacityReservation;
        if (!hands.IsCarrying || !hands.CarriedGood.GoodAmount.Equals(Unit) ||
            !reservations.HasReservedCapacity || hold.Inventory!=order.Plan.Source ||
            !hold.GoodAmount.Equals(Unit))
            throw new InvalidDataException("Runner lost the bucket or its return slot");
    }

    private void ReleaseSlot()
    {
        RequireBucket();
        reservations.UnreserveCapacity();
    }

    private ExecutorStatus Refill()
    {
        var tank=order.Plan.Source;
        if (!order.Routes.IsSource(tank)) throw new InvalidDataException("Missing return tank");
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
