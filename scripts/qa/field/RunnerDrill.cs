#if RUNNER_DRILL
using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.GameDistricts;
using Timberborn.TemplateInstantiation;
using Timberborn.TemplateSystem;
using Timberborn.WaterSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Core;

namespace Wildfire.Research;

// The fixture asks workplaces for help through their normal decision cycle.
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
    private readonly BorrowedDutyWorkplaceOrder priority=new();
    internal RunnerDuty Duty;
    internal Workplace Post => GetComponent<Workplace>();
    internal bool Available => ResponseWorkplace.Available(Post);
    internal Vector3? Entrance => Available
        ? RunnerRoutes.Accesses(GetComponent<EntityComponent>()).Select(p=>(Vector3?)p).SingleOrDefault()
        : null;
    internal void Arm(bool armed)
    {
        if (armed) priority.Promote(Post, this);
        else priority.Restore();
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (Duty==null || !Duty.CanClaim(this)) return Decision.ReleaseNow();
        var trip=agent.GetComponent<RunnerTrip>();
        if (!trip || !trip.Free || agent.GetComponent<Worker>().Workplace!=Post)
            return Decision.ReleaseNow();
        return Duty.TryRespond(this,trip);
    }
}

// One shared request. Only an actual native work decision with a viable
// route may claim it. No interruption of cutting, cargo, rest or travel.
internal sealed class RunnerDuty
{
    internal static int Preparation(GroveTrial trial) => trial.Pair && !trial.Backup ? 435 : 320;
    internal bool Open { get; private set; }
    private RunnerOffer[] posts;
    internal Workplace Donor;
    private bool armed;
    private readonly HashSet<Workplace> dismissed=new();

    internal bool CanClaim(RunnerOffer offer) =>
        Open && offer.Available && !dismissed.Contains(offer.Post);
    private RunnerTrip worker;
    internal int Step;
    internal RunnerRoutes Routes;
    internal RunnerPlan Plan;
    internal int Ignition;
    internal Vector3 Home;
    internal Vector3Int Tree;
    internal IWaterService Water;
    internal bool Complete;
    internal bool Detached;
    internal bool BackupTrial => Pair && interruption!=null;
    internal bool AllowBackup=true;
    private GroveAlarm alarm;
    internal bool Shift { get; private set; }
    internal bool StayOnWatch=true;
    internal int Incidents { get; private set; }
    internal int PreviousSpend { get; private set; }
    internal bool Declined { get; private set; }
    internal bool TargetOut;
    internal bool Reassigned => dismissed.Count>0;
    internal bool Allow=true;
    internal WaterReserve Reserve;
    internal RunnerDemand Demand;
    internal bool Recall;
    internal bool Retreated;
    internal int EarliestPickup;
    internal string Activity="Watching the grove";
    internal string Receipt="No water used";
    internal int Paid;
    internal bool Loaded;
    internal Vector3? WaterHaul => timber.WaterHaul;
    internal Vector3? Position => worker && !Complete ? worker.Transform.position : null;
    internal bool Pair => posts.Length==2;
    internal bool North => Pair && Donor && Donor.GetComponent<BlockObject>().Coordinates.y==24;
    internal string Station => North ? "North" : "South";
    internal Vector3? OtherLoad()
    {
        if (!Pair) return null;
        foreach (var post in posts)
        foreach (var actor in post.Post.AssignedWorkers)
        {
            if (actor.GetComponent<RunnerTrip>()==worker) continue;
            var hands=actor.GetComponent<GoodCarrier>();
            if (hands.IsCarrying && hands.CarriedGood.GoodAmount.GoodId=="Log")
                return actor.Transform.position;
        }
        return null;
    }
    internal RunnerTankRemoval Removal;
    private RunnerOutage outage;
    internal bool OutageTrial => outage!=null;
    internal string StorageStatus => outage?.Offline==true ? outage.Storage : null;
    private RunnerInterruption interruption;
    private RunnerTimber timber;

    internal static RunnerDuty Prepare(EntityRegistry registry,GroveSite site,IWaterService water,TreeCuttingArea area,GroveFuel fuel,GroveTrial trial)
    {
        var offers=registry.Entities.Where(e=>e.TryGetComponent(out BlockObject b) && b.Positioned &&
            !b.IsPreview && e.GetComponent<TemplateSpec>().TemplateName=="LumberjackFlag.Folktails")
            .Select(e=>e.GetComponent<RunnerOffer>()).ToArray();
        if (offers.Length!=(trial.Pair ? 2 : 1))
            throw new InvalidDataException("Wrong number of donor flags");
        var district=offers[0].GetComponent<DistrictBuilding>();
        var post=new RunnerDuty { posts=offers, timber=new RunnerTimber(registry,area,trial) };
        foreach (var offer in offers)
        {
            if (offer.GetComponent<DistrictBuilding>().District!=district.District)
                throw new InvalidDataException("Expected one district");
            offer.Duty=post;
        }
        post.Shift=trial.Shift;
        post.alarm=new GroveAlarm(trial.ResumeBucket);
        post.Incidents=trial.ResumeBucket ? 1 : 0;
        if (trial.Interrupt) post.interruption=new RunnerInterruption();
        if (trial.Outage) post.outage=new RunnerOutage(registry);
        post.Recall=trial.Recall || (trial.Outage && !trial.OutageDelivery);
        // Delay pickup only for the spreading front and competing order.
        // Ordinary flame, path and stock checks still decide the trip.
        post.EarliestPickup=trial.Front ? 560 : trial.Demand ? 200 : 0;
        if (trial.Demand) post.Demand=new RunnerDemand();
        // The recall comparison opens both tanks to exercise route ranking.
        post.Reserve=new WaterReserve(trial.Recall ? 20 : 120);
        post.Routes=new RunnerRoutes(site,fuel,district);
        post.Ignition=trial.Ignition;
        post.Tree=site.Position(trial.Ignition);
        post.Water=water;
        if (trial.ResumeBucket)
        {
            var loaded=registry.Entities.Where(e=>e.TryGetComponent(out RunnerTrip trip) && trip.Restoring)
                .Select(e=>e.GetComponent<RunnerTrip>()).ToArray();
            if (loaded.Length!=1) throw new InvalidDataException($"Expected one saved runner, got {loaded.Length}");
            post.worker=loaded[0];
            var donor=offers.Single(o=>o.Post==post.worker.SavedFlag);
            post.Donor=donor.Post;
            // A dismissed worker only needs the return tank. A paused
            // flag can have an enabled workplace but no valid entrance.
            if (!trial.Interrupt) post.Home=donor.Entrance ?? throw new InvalidDataException("Missing donor entrance");
            post.worker.Resume(post,site,trial.Interrupt);
            post.interruption?.Bind(post,post.worker);
        }
        Debug.Log($"RUNNER ready target={post.Tree} flags={offers.Length}");
        return post;
    }

    internal void MarkEarly() => timber.MarkEarly();

    internal void Observe(int step,GroveFuel fuel,GroveSite site)
    {
        Step=step;
        bool burning=Routes.StillBurning(Ignition);
        Demand?.Observe(this);
        outage?.Observe(this,worker);
        interruption?.Observe(this,worker);
        if (worker && !Complete)
        {
            Routes.ReadFire();
            var p=worker.Transform.position;
            var hands=worker.GetComponent<GoodCarrier>();
            int units=hands.IsCarrying ? hands.CarriedGood.GoodAmount.Amount : 0;
            Debug.Log(FormattableString.Invariant($"RUNNER position {step} {p.x:R} {p.z:R} {p.y:R} {units}"));
        }
        if (Complete && Detached && CanReopen(burning))
        {
            dismissed.Add(Donor);
            worker=null;
            Donor=null;
            Plan=null;
            Detached=Complete=false;
            Ring();
        }
        if (Complete && worker && !Detached && Incidents==1) timber.AfterReturn(this,worker);
        if (Complete && Detached && ResponseWorkplace.Available(Donor) && Donor.NumberOfAssignedWorkers==1)
            timber.AfterReturn(this,Donor.AssignedWorkers.Single().GetComponent<RunnerTrip>());
        if (Open && !burning)
        {
            Open=false;
            Complete=true;
            Activity="Alarm cleared before dispatch";
        }
        if (armed && !Open)
        {
            // Never mutate the behavior list inside its native iteration.
            foreach (var post in posts) post.Arm(false);
            armed=false;
        }
        if (step==800 && Allow && !Complete) throw new InvalidDataException("No completed runner trip within two minutes");
        if (!Shift && Incidents>0) return;
        if (alarm.Observe(fuel) is not int tile) return;
        if (Incidents>0 && !BeginNextIncident()) return;
        Incidents++;
        Ignition=tile;
        Tree=site.Position(tile);
        Debug.Log($"GROVE alert {step} fire={Incidents} tile={tile}");
        if (!Allow)
        {
            Activity="Dispatch disabled";
            Debug.Log($"RUNNER held {step}");
            return;
        }
        Ring();
    }

    private bool BeginNextIncident()
    {
        // Never overwrite a live job or its reservation. The interruption
        // and timber cut belong to the first incident of this experiment.
        if (!Complete || Loaded || Open) return false;
        Debug.Log($"GROVE next incident {Step}");
        if (!StayOnWatch)
        {
            Declined=true;
            Activity="New fire   /   duty ended";
            Debug.Log($"GROVE declined {Step}");
            return false;
        }
        PreviousSpend+=Paid;
        Paid=0;
        Plan=null;
        worker=null;
        Donor=null;
        dismissed.Clear();
        Detached=Complete=Retreated=TargetOut=false;
        Receipt="No water taken for this fire";
        return true;
    }

    // Do not offer a second trip until the first has settled its cargo.
    // A spent bucket stays spent. Only another workplace can take over.
    private bool CanReopen(bool burning) => Allow && AllowBackup && burning && !Loaded && Paid==0 &&
        posts.Any(p=>p && p.Post!=Donor && p.Available && !dismissed.Contains(p.Post));

    private void Ring()
    {
        Activity=Reassigned ? "Looking for another flag" : "Waiting for a free worker";
        foreach (var offer in posts)
        {
            if (!offer || dismissed.Contains(offer.Post)) continue;
            Debug.Log($"RUNNER offer {Step} home={offer.Entrance} workers={offer.Post.NumberOfAssignedWorkers}");
            offer.Arm(true);
        }
        Open=armed=true;
        Debug.Log(Reassigned ? $"RUNNER reopened {Step}" : $"RUNNER alarm {Step}");
    }

    internal Decision TryRespond(RunnerOffer offer,RunnerTrip trip)
    {
        if (offer.Entrance is not Vector3 entrance) return Decision.ReleaseNow();
        Home=entrance;
        Plan=trip.Choose(this);
        if (Plan==null)
        {
            Activity="Waiting for a safe water route";
            Debug.Log($"RUNNER unavailable {Step} home={Home}");
            return Decision.ReleaseNow();
        }
        Donor=offer.Post;
        if (!trip.Start(this)) return Decision.ReleaseNow();
        Open=false;
        worker=trip;
        Activity="Heading to the tank";
        Debug.Log($"RUNNER donor {Step} home={Home}");
        Debug.Log($"RUNNER accepted {Step}");
        return Decision.ReleaseWhenFinished(trip);
    }
}
#endif
