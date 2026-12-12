#if RUNNER_DRILL
using Timberborn.BehaviorSystem;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Research;

// A single supported state for the save experiment. Timberborn serializes
// the actor, hands, reservation and installed walk. Never take a second unit.
public sealed partial class RunnerTrip
{
    private static readonly ComponentKey Key = new("Wildfire.LoadedWalkV1");
    private static readonly PropertyKey<Workplace> Donor = new("Flag");
    private static readonly PropertyKey<Inventory> Source = new("Source");
    private static readonly PropertyKey<int> Stand = new("Stand");
    private static readonly PropertyKey<int> PickedUp = new("Pickup");
    private static readonly PropertyKey<int> SavedStep = new("Step");
    private Workplace savedFlag;
    private Inventory savedTank;
    private int savedStand;
    internal bool Restoring { get; private set; }

    public void Save(IEntitySaver saver)
    {
        if (!order || order.Complete) return;
        if (order.Step!=GroveTrial.BucketStep || leg!=Leg.Deliver || !order.Loaded)
            throw new InvalidDataException("Only a loaded outbound checkpoint is supported");
        RequireBucket();
        var saved = saver.GetComponent(Key);
        saved.Set(SavedStep,order.Step);
        saved.Set(PickedUp,pickup);
        saved.Set(Stand,order.Plan.Tile);
        saved.Set(Source,order.Plan.Source,references.Of<Inventory>());
        saved.Set(Donor,order.GetComponent<Workplace>(),references.Of<Workplace>());
        walk.Save(saver);
        Debug.Log($"RUNNER saved {order.Step} pickup={pickup} tile={order.Plan.Tile}");
    }

    public void Load(IEntityLoader loader)
    {
        var saved = loader.GetComponent(Key);
        if (saved.Get(SavedStep)!=GroveTrial.BucketStep)
            throw new InvalidDataException("Unexpected bucket checkpoint");
        pickup = saved.Get(PickedUp);
        savedStand = saved.Get(Stand);
        savedTank = saved.Get(Source,references.Of<Inventory>());
        savedFlag = saved.Get(Donor,references.Of<Workplace>());
        GetComponent<WalkToPositionExecutor>().Load(loader);
        Restoring=true;
    }

    internal void Resume(RunnerOffer offer, GroveSite site)
    {
        if (!Restoring || !GetComponent<BehaviorManager>().IsRunningExecutor<RunnerTrip>() ||
            savedFlag!=offer.GetComponent<Workplace>() || savedFlag!=GetComponent<Worker>().Workplace ||
            !offer.Routes.IsSource(savedTank) || pickup<=44 || pickup>=GroveTrial.BucketStep ||
            (uint)savedStand>=(uint)site.Extent.Count)
            throw new InvalidDataException("Loaded trip does not match the flag or tank");
        var cell=site.Position(savedStand);
        if (cell.z!=offer.Tree.z || Math.Abs(cell.x-offer.Tree.x)+Math.Abs(cell.y-offer.Tree.y)!=1)
            throw new InvalidDataException("Loaded pouring position is not adjacent");
        BindTrip(offer);
        leg=Leg.Deliver;
        destination=new Vector3(cell.x+.5f,cell.z,cell.y+.5f);
        var tap=RunnerRoutes.Accesses(savedTank.GetComponent<global::Timberborn.EntitySystem.EntityComponent>()).Single();
        order.Plan=new RunnerPlan(savedTank,tap,destination,savedStand,default);
        RequireBucket();
        order.Loaded=true;
        order.Paid=1;
        order.Activity="Carrying water to the fire";
        order.Receipt="One bucket taken before the save";
        order.Step=GroveTrial.BucketStep;
        order.Routes.ReadFire();
        Restoring=false;
        Debug.Log($"RUNNER restored {order.Step} pickup={pickup} tile={savedStand} slow={hands.IsMovementSlowed}");
    }
}
#endif
