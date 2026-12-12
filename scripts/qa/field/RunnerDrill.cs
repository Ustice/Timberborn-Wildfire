#if RUNNER_DRILL
using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Cutting;
using Timberborn.GameDistricts;
using Timberborn.TemplateInstantiation;
using Timberborn.TemplateSystem;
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
    internal int EarliestPickup;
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
        // Exercise a changing route with ordinary dry spread. This delays
        // pickup only. The observed flames decide whether to turn around.
        post.EarliestPickup=trial.Front ? 560 : 0;
        // The recall comparison opens both tanks to exercise route ranking.
        post.Reserve=new WaterReserve(trial.Recall ? 20 : 120);
        post.Routes=new RunnerRoutes(site,fuel,flag.GetComponent<DistrictBuilding>(),post.Reserve);
        post.Home=RunnerRoutes.Accesses(flag).Single();
        post.Ignition=trial.Ignition;
        post.Tree=site.Position(trial.Ignition);
        post.Water=water;
        if (trial.ResumeBucket)
        {
            post.worker=registry.Entities.Where(e=>e.TryGetComponent(out RunnerTrip trip) && trip.Restoring)
                .Single().GetComponent<RunnerTrip>();
            post.worker.Resume(post,site);
        }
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
#endif
