#if RUNNER_DRILL
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Research;

// Two supported legs for the save experiment. Timberborn serializes
// the actor, hands, reservation and installed walk. Never take a second unit.
public sealed partial class RunnerTrip
{
    private static readonly ComponentKey Key = new("Wildfire.LoadedWalkV1");
    private static readonly PropertyKey<Workplace> Donor = new("Flag");
    private static readonly PropertyKey<Inventory> Source = new("Source");
    private static readonly PropertyKey<int> Stand = new("Stand");
    private static readonly PropertyKey<int> PickedUp = new("Pickup");
    private static readonly PropertyKey<int> SavedStep = new("Step");
    private static readonly PropertyKey<bool> Returning = new("Returning");
    private static readonly PropertyKey<bool> BackupAllowed = new("BackupAllowed");
    internal Workplace SavedFlag => savedFlag;
    private static readonly PropertyKey<bool> StayOnWatch = new("StayOnWatch");
    private bool? savedWatch;
    private bool? savedBackup;
    private bool returning;
    private Workplace savedFlag;
    private Inventory savedTank;
    private int savedStand;
    internal bool Restoring { get; private set; }

    public void Save(IEntitySaver saver)
    {
        if (order==null || order.Complete) return;
        if (order.Step!=GroveTrial.BucketStep || leg!=(order.Detached ? Leg.Refill : Leg.Deliver) || !order.Loaded)
            throw new InvalidDataException("Expected a loaded delivery or interrupted return");
        RequireBucket();
        if (!OwnsSlot() || storage!=order.Plan.Source)
            throw new InvalidDataException("Missing saved return slot");
        var saved = saver.GetComponent(Key);
        if (order.Detached) saved.Set(Returning,true);
        if (order.BackupTrial) saved.Set(BackupAllowed,order.AllowBackup);
        if (order.Shift) saved.Set(StayOnWatch,order.StayOnWatch);
        saved.Set(SavedStep,order.Step);
        saved.Set(PickedUp,pickup);
        saved.Set(Stand,order.Plan.Tile);
        saved.Set(Source,order.Plan.Source,references.Of<Inventory>());
        saved.Set(Donor,order.Donor,references.Of<Workplace>());
        walk.Save(saver);
        Debug.Log($"RUNNER saved {order.Step} pickup={pickup} tile={order.Plan.Tile}");
    }

    public void Load(IEntityLoader loader)
    {
        var saved = loader.GetComponent(Key);
        if (saved.Get(SavedStep)!=GroveTrial.BucketStep)
            throw new InvalidDataException("Unexpected bucket checkpoint");
        returning=saved.Has(Returning) && saved.Get(Returning);
        savedWatch=saved.Has(StayOnWatch) ? saved.Get(StayOnWatch) : null;
        savedBackup=saved.Has(BackupAllowed) ? saved.Get(BackupAllowed) : null;
        pickup = saved.Get(PickedUp);
        savedStand = saved.Get(Stand);
        savedTank = saved.Get(Source,references.Of<Inventory>());
        savedFlag = saved.Get(Donor,references.Of<Workplace>());
        GetComponent<WalkToPositionExecutor>().Load(loader);
        Restoring=true;
        Debug.Log($"RUNNER loaded pickup={pickup} returning={returning}");
    }

    internal void Resume(RunnerDuty offer, GroveSite site,bool interrupted)
    {
        var workplace=GetComponent<Worker>().Workplace;
        bool expectedJob=returning ? !workplace : workplace==savedFlag;
        if (!Restoring || !GetComponent<BehaviorManager>().IsRunningExecutor<RunnerTrip>() ||
            !savedFlag || savedFlag!=offer.Donor || returning!=interrupted || !expectedJob ||
            savedFlag.GetComponent<PausableBuilding>().Paused!=returning ||
            !offer.Routes.IsSource(savedTank) || pickup<=44 || pickup>=GroveTrial.BucketStep ||
            (uint)savedStand>=(uint)site.Extent.Count)
            throw new InvalidDataException("Loaded trip does not match the flag or tank");
        var cell=site.Position(savedStand);
        if (cell.z!=offer.Tree.z || Math.Abs(cell.x-offer.Tree.x)+Math.Abs(cell.y-offer.Tree.y)!=1)
            throw new InvalidDataException("Loaded pouring position is not adjacent");
        if (offer.Shift!=savedWatch.HasValue || offer.BackupTrial!=savedBackup.HasValue)
            throw new InvalidDataException("Checkpoint and district policy do not match");
        if (savedBackup is bool allowed)
        {
            offer.AllowBackup=allowed;
            Debug.Log($"RUNNER policy backup={allowed}");
        }
        if (savedWatch is bool watch)
        {
            offer.StayOnWatch=watch;
            Debug.Log($"GROVE restored watch={watch}");
        }
        BindTrip(offer);
        leg=returning ? Leg.Refill : Leg.Deliver;
        order.Detached=returning;
        var stand=new Vector3(cell.x+.5f,cell.z,cell.y+.5f);
        var tap=RunnerRoutes.Accesses(savedTank.GetComponent<global::Timberborn.EntitySystem.EntityComponent>()).Single();
        storage=savedTank;
        returnTap=tap;
        destination=returning ? tap : stand;
        order.Plan=new RunnerPlan(savedTank,tap,stand,savedStand,default);
        RequireBucket();
        if (!OwnsSlot() || storage!=order.Plan.Source)
            throw new InvalidDataException("Missing saved return slot");
        order.Loaded=true;
        order.Paid=1;
        order.Activity=returning ? "Returning unused water" : "Carrying water to the fire";
        order.Receipt="One bucket taken before the save";
        order.Step=GroveTrial.BucketStep;
        order.Routes.ReadFire();
        Restoring=false;
        Debug.Log($"RUNNER restored {order.Step} pickup={pickup} tile={savedStand} slow={hands.IsMovementSlowed}");
    }
}
#endif
