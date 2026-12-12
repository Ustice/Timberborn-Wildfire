#if RUNNER_DRILL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BaseComponentSystem;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Cutting;
using Timberborn.Goods;
using Timberborn.GameDistricts;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TemplateInstantiation;
using Timberborn.TemplateSystem;
using Timberborn.WalkingSystem;
using Timberborn.WaterSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Core;

namespace Wildfire.Research;

// Compiled only into the disposable runner experiment. A single idle
// lumberjack may take the alarm through ordinary workplace arbitration.
[Context("Game")]
public sealed class RunnerConfiguration : Configurator
{
    protected override void Configure()
    {
        Bind<RunnerOffer>().AsTransient();
        Bind<RunnerTrip>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder=new();
            builder.AddDecorator<AdultSpec,RunnerTrip>();
            builder.AddDecorator<Workplace,RunnerOffer>();
            return builder.Build();
        }
    }
}

public sealed class RunnerOffer : WorkplaceBehavior
{
    internal const int Preparation=320;
    private readonly BorrowedDutyWorkplaceOrder priority=new();
    private bool open;
    private RunnerTrip worker;
    internal int Step;
    internal RunnerRoutes Routes;
    internal RunnerPlan Plan;
    internal int Ignition;
    internal Vector3 Home;
    internal Vector3Int Tree;
    internal IWaterService Water;
    internal bool Complete;
    internal bool Allow=true;
    internal WaterReserve Reserve;
    internal bool Recall;
    internal string Activity="Watching the grove";
    internal string Receipt="No water used";
    internal int Paid;
    internal bool Loaded;
    internal Vector3? Position => worker && !Complete ? worker.Transform.position : null;
    private TreeCuttingArea cutting;
    private static readonly Vector3Int[] Timber={new(23,11,4)};
    private Cuttable target;
    private bool marked,carried;
    private int cuts;

    internal static RunnerOffer Prepare(EntityRegistry registry,GroveSite site,IWaterService water,TreeCuttingArea area,GroveFuel fuel,GroveTrial trial)
    {
        EntityComponent Find(string template, Vector3Int at) => registry.Entities.Single(e=>
            e.TryGetComponent(out BlockObject b) && b.Positioned && !b.IsPreview && b.Coordinates==at &&
            e.GetComponent<TemplateSpec>().TemplateName==template);
        var flag=Find("LumberjackFlag.Folktails",new Vector3Int(25,16,4));
        var post=flag.GetComponent<RunnerOffer>();
        post.cutting=area;
        post.target=Find("Pine",Timber[0]).GetComponent<Cuttable>();
        if (area.CuttingArea.Any() || post.target.Yielder.Yield.Amount!=2)
            throw new InvalidDataException("Expected one unmarked control pine");
        post.Recall=trial.Recall;
        // The recall comparison opens both tanks to exercise route ranking.
        post.Reserve=new WaterReserve(trial.Recall ? 20 : 120);
        post.Routes=new RunnerRoutes(site,fuel,flag.GetComponent<DistrictBuilding>(),post.Reserve);
        post.Home=RunnerRoutes.Accesses(flag).Single();
        post.Ignition=trial.Ignition;
        post.Tree=site.Position(trial.Ignition);
        post.Water=water;
        Debug.Log($"RUNNER ready target={post.Tree} home={post.Home} workers={flag.GetComponent<Workplace>().NumberOfAssignedWorkers}");
        return post;
    }

    // This tree is outside the fire volume. Let the flag assign its own
    // woodcutting job after native movement has returned to the workplace.
    private void AfterReturn()
    {
        if (!marked)
        {
            marked=true;
            target.WasCut+=OnCut;
            cutting.AddCoordinates(Timber);
            Debug.Log($"RUNNER mark {Step}");
        }
        var hands=worker.GetComponent<GoodCarrier>();
        if (carried || !hands.IsCarrying || hands.CarriedGood.GoodAmount.GoodId!="Log") return;
        if (cuts!=1 || hands.CarriedGood.GoodAmount.Amount!=2)
            throw new InvalidDataException("Unmatched lumberjack pickup");
        carried=true;
        Activity="Back to logging";
        Debug.Log($"RUNNER resumed {Step} logs=2");
        cutting.RemoveCoordinates(Timber);
        target.WasCut-=OnCut;
    }

    private void OnCut(object sender,EventArgs args) => cuts++;

    internal void Observe(int step,bool burning)
    {
        Step=step;
        if (worker && !Complete)
        {
            Routes.ReadFire();
            var p=worker.Transform.position;
            var hands=worker.GetComponent<GoodCarrier>();
            int units=hands.IsCarrying ? hands.CarriedGood.GoodAmount.Amount : 0;
            Debug.Log(FormattableString.Invariant($"RUNNER position {step} {p.x:R} {p.z:R} {p.y:R} {units}"));
        }
        if (Complete) AfterReturn();
        if (step>44 && !open) priority.Update(GetComponent<Workplace>(),this,false);
        if (step==800 && Allow && !Complete) throw new InvalidDataException("No completed runner trip within two minutes");
        if (step!=44) return;
        if (!burning) throw new InvalidDataException("Expected flame on the first pine");
        if (!Allow)
        {
            Activity="Dispatch disabled";
            Debug.Log($"RUNNER held {step}");
            return;
        }
        Activity="Waiting for a free worker";
        var workplace=GetComponent<Workplace>();
        Debug.Log("RUNNER offers "+string.Join(",",workplace.WorkplaceBehaviors.Select(b=>b.GetType().Name)));
        open=true;
        priority.Update(workplace,this,true);
        Debug.Log($"RUNNER alarm {Step}");
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!open) return Decision.ReleaseNow();
        var trip=agent.GetComponent<RunnerTrip>();
        if (!trip || !trip.Free) return Decision.ReleaseNow();
        open=false;
        Plan=trip.Choose(this);
        if (Plan==null)
        {
            Activity="No safe trip with spare water";
            Allow=false;
            Debug.Log($"RUNNER unavailable {Step}");
            return Decision.ReleaseNow();
        }
        worker=trip;
        Activity="Heading to the tank";
        Debug.Log($"RUNNER accepted {Step}");
        return trip.Start(this) ? Decision.ReleaseWhenFinished(trip) : Decision.ReleaseNow();
    }
}

public sealed class RunnerTrip(INavigationService navigation) : BaseComponent, IExecutor
{
    private static readonly GoodAmount Unit=new("Water",1);
    private RunnerOffer order;
    private WalkToPositionExecutor walk;
    private GoodCarrier hands;
    private Vector3 destination;
    private enum Leg { Fetch, Deliver, Refill, Return }
    private int pickup;
    private GoodReserver reservations;
    private Walker walker;
    private Leg leg;
    internal bool Free => !GetComponent<GoodCarrier>().IsCarrying &&
        !GetComponent<GoodReserver>().HasReservedStock && !GetComponent<GoodReserver>().HasReservedCapacity;

    internal RunnerPlan Choose(RunnerOffer offer) =>
        offer.Routes.Choose(navigation,GetComponent<Navigator>().CurrentAccessOrPosition(),offer.Home,offer.Ignition);

    internal bool Start(RunnerOffer offer)
    {
        order=offer;
        walk=GetComponent<WalkToPositionExecutor>();
        hands=GetComponent<GoodCarrier>();
        reservations=GetComponent<GoodReserver>();
        walker=GetComponent<Walker>();
        return Launch(Leg.Fetch,order.Plan.Tap);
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
        if (leg==Leg.Deliver && RecallReason() is string reason)
            return TurnBack(reason);
        var status=walk.Tick(hours);
        if (status==ExecutorStatus.Running) return status;
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        if (status==ExecutorStatus.Failure || !navigation.InStoppingProximity(current,destination))
            throw new InvalidDataException($"Runner failed {leg} at {current}");
        if (leg==Leg.Fetch)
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
        if (leg==Leg.Refill) return Refill();
        if (leg==Leg.Deliver)
        {
            ReleaseSlot();
            hands.EmptyHands();
            order.Water.AddCleanWater(order.Tree,.2f);
            order.Loaded=false;
            order.Activity="Poured one bucket   /   returning";
            Debug.Log($"RUNNER poured {order.Step} at={current} tile={order.Ignition} volume=0.2");
            return Launch(Leg.Return,order.Home) ? ExecutorStatus.Running : ExecutorStatus.Failure;
        }
        if (!Free || GetComponent<Worker>().Workplace!=order.GetComponent<Workplace>())
            throw new InvalidDataException("Wrong donor or cargo after trip");
        order.Complete=true;
        order.Activity="Worker back at the flag";
        Debug.Log($"RUNNER home {order.Step}");
        return ExecutorStatus.Success;
    }

    private string RecallReason()
    {
        if (order.Recall && order.Step-pickup>=48) return "drill";
        if (!order.Routes.StillBurning(order.Ignition)) return "out";
        var previous=Transform.position;
        foreach (var corner in walker.PathCorners)
        {
            if (!order.Routes.Clear(previous,corner.Position)) return "flame";
            previous=corner.Position;
        }
        return order.Routes.Clear(previous,destination) ? null : "flame";
    }

    private ExecutorStatus TurnBack(string reason)
    {
        var current=GetComponent<Navigator>().CurrentAccessOrPosition();
        if (!order.Routes.Distance(navigation,current,order.Plan.Tap).HasValue ||
            !Launch(Leg.Refill,order.Plan.Tap))
            throw new InvalidDataException("No safe route back to the original tank");
        Debug.Log($"RUNNER recall {order.Step} reason={reason}");
        order.Activity="Taking unused water back";
        return ExecutorStatus.Running;
    }

    private void ReleaseSlot()
    {
        var hold=reservations.CapacityReservation;
        if (!hands.IsCarrying || !hands.CarriedGood.GoodAmount.Equals(Unit) ||
            !reservations.HasReservedCapacity || hold.Inventory!=order.Plan.Source ||
            !hold.GoodAmount.Equals(Unit))
            throw new InvalidDataException("Runner lost the bucket or its return slot");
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
        return Launch(Leg.Return,order.Home) ? ExecutorStatus.Running : ExecutorStatus.Failure;
    }

    public void Save(global::Timberborn.WorldPersistence.IEntitySaver saver) {}
    public void Load(global::Timberborn.WorldPersistence.IEntityLoader loader) {}
}
#endif
