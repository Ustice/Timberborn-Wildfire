using System;
using System.IO;
using Bindito.Core;
using Timberborn.CameraSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.Forestry;
using Timberborn.SingletonSystem;
using Timberborn.SelectionSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.TickSystem;
using Timberborn.TerrainSystem;
using Timberborn.TimeSystem;
using Timberborn.WaterSystem;
using Timberborn.WindSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Research;

[Context("Game")]
public sealed class GroveConfiguration : Configurator
{
    protected override void Configure() => Bind<GroveProbe>().AsSingleton();
}

// Fixture only. The second run creates temporary water-only walls and a measured
// water pulse. Never register in a persistent settlement.
public sealed partial class GroveProbe(GameLoader loader, SpeedManager speed, CameraService camera,
#if RUNNER_DRILL
    EntityService entityService,
#endif
    ITickService clock, EntityRegistry entities, IThreadSafeWaterMap water, IWaterService service,
    ITickableSingletonService phase, ISingletonLoader saves, TreeCuttingArea cutting, EntitySelectionService selection,
    ISoilMoistureService moisture, ISoilContaminationService soil, ITerrainService terrain, WindService wind, Ticker ticker, GameSaver gameSaver, CharacterPopulation population) : ILoadableSingleton, ISaveableSingleton, ITickableSingleton, IUpdatableSingleton, IDisposable
{
#if FOREST_DRILL
    private readonly string path = GroveDrill.Directory;
    private bool IsTrial => loader.LoadedSave?.SaveName==GroveDrill.Name;
#else
    private readonly string path = Environment.GetEnvironmentVariable("FIELD_DIR");
    private bool IsTrial => loader.LoadedSave?.SaveName=="QA-Grove44-Disposable" && !string.IsNullOrEmpty(path);
#endif
    private double[] depths;
    private AssetBundle bundle;
    private GroveVolume grove;
    private GroveView view;
    private GroveSite site;
    private GroveControls controls;
    private GroveBreakControls planner;
    private BucketPlan buckets;
    private int WallHeight => buckets?.Height ?? 1;
    private GroveTank tank;
    private bool unconfined;
    private GroveTrial trial;
    private GroveWind recording;
    private GroveTrace trace;
    private GroveRoots roots;
    private GroveIrrigation irrigation;
    private GroveTraffic traffic;
    private GroveAshView ash;
    private bool active, wet, finished;
    private int frames, cooldown, sequence, lastFilmStep;
    private float nextCapture;
    private int releaseTrialStart;
    private int drainDelay, waiting;
    private bool supplied, releaseShot;
    private double elapsed;

    public void UpdateSingleton()
    {
        if (finished || !IsTrial) return;
        try
        {
            if (recovery!=null)
            {
                if (recovered) Finish();
                return;
            }
            if (++frames < 60) { speed.ChangeSpeed(0); return; }
            if (frames==60)
            {
                bool forest=File.Exists(Path.Combine(path,"forest"));
                bool repeat=File.Exists(Path.Combine(path,"second-fire"));
                bool verify=File.Exists(Path.Combine(path,"verify-scars"));
                if (loadedOutlet!=null && loadedIncident==null) throw new InvalidDataException("Outlet without fire");
                if (loadedIncident!=null && (scars!=null || pending!=null || verify || repeat))
                    throw new InvalidDataException("Mixed incident and other saved state");
                if (ground!=null)
                {
                    if (scars==null) throw new InvalidDataException("Expected settled ground with scars");
                    var deposits=GroveGround.Read(ground,forest ? GroveTrial.ForestExtent.Count : GroveFuel.Count);
                    var total=deposits.Total();
                    Debug.Log(FormattableString.Invariant($"GROVE ground restored {total.Mass:R} {total.Tagged:R} test={deposits.TestTag}"));
                }
                if (repeat && (scars==null || verify || pending!=null))
                    throw new InvalidDataException("Expected an aftermath for the second fire");
                if (!repeat && (scars!=null || verify))
                {
                    if (pending!=null || scars==null) throw new InvalidDataException("Expected only a completed living fire");
                    var review=new GroveSite(entities,true,forest:forest);
                    if (File.Exists(Path.Combine(path,"ridge-pines"))) review.ReadHeights(terrain,true);
                    var fuel=new GroveFuel(review.Extent,new byte[review.Extent.Count]);
                    review.RestoreScars(fuel,scars);
                    review.Report(fuel);
                    if (forest && File.Exists(Path.Combine(path,"recover-log")))
                    {
                        traffic=new GroveTraffic(path,population,entities,review);
                        recovery=new GroveRecovery(cutting,entities,review,fuel);
                        speed.ChangeSpeed(3);
                        return;
                    }
                    Finish();
                    return;
                }
                trial=new GroveTrial(path,Environment.GetEnvironmentVariable("GROVE_RELEASE"),pending!=null,repeat);
                if (trial.Continuing)
                {
                    if (loadedIncident==null) throw new InvalidDataException("Missing active fire");
                    trial.RestoreBurnPlan(loadedPlan);
                }
                else if (loadedPlan!=null) throw new InvalidDataException("Active drill needs a matching continuation");
                if (trial.ResumeBucket && loadedIncident==null) throw new InvalidDataException("Missing bucket fire");
                if (trial.SaveIncident || trial.Continuing || trial.ResumeBucket || trial.SaveBucket) incident=new GroveIncident(trial.Recording,trial.OffsetTicks,trial.Forest);
                if (loadedIncident!=null && incident==null)
                    throw new InvalidDataException("Loaded fire needs save-incident");
                releaseTrialStart=trial.Release;
                drainDelay=trial.DrainDelay;
                buckets=trial.Buckets;
                if (trial.Patch && releaseTrialStart!=0) Debug.Log($"GROVE gate {releaseTrialStart} delay={drainDelay}");
                wet=releaseTrialStart!=0 || trial.Sensor;
                if (trial.Recording==null) waiting=trial.OffsetTicks;
                else
                {
                    recording=new GroveWind(trial.Recording,trial.OffsetTicks);
                    Debug.Log($"GROVE replay {trial.OffsetTicks}");
                }
                unconfined=trial.Spill;
                if (trial.Reserve!=null) tank=new GroveTank(entities,trial.Reserve);
                bundle=AssetBundle.LoadFromFile(Path.Combine(path,"field"));
                site=new GroveSite(entities,trial.Patch,trial.WaitForCooling ? new SalvageDelay() : null,trial.Forest);
                var center=site.Center;
                var focus=trial.RidgeFilm || trial.Planning ? new Vector3(-1,-1,-2.25f) : new Vector3(0,-1,-1);
                if (trial.Forest && trial.PlanBreak) focus.z-=2;
                camera.RestoreState(trial.Watch && trial.Pair
                    ? new CameraState(center+new Vector3(-10,-1,5),.6f,0,58)
                    : trial.Watch
                    ? new CameraState(center+new Vector3(-7,-1,2),.15f,0,58)
                    : new CameraState(center+focus,trial.Forest && !trial.Planning ? -.85f : -1.75f,0,58));
                if (trial.Planning)
                {
                    planner=new GameObject("Wildfire forest plan").AddComponent<GroveBreakControls>();
                    planner.Configure(site,trial,recording,tank);
                }
                else if (trial.Interactive)
                {
                    controls=new GameObject("Wildfire trial controls").AddComponent<GroveControls>();
                    controls.Configure(site,tank,trial);
                }
                else Start();
            }
#if RUNNER_DRILL
            if (ChooseWatch()) return;
#endif
            if (planner && grove==null)
            {
                if (!planner.Submitted)
                {
                    speed.ChangeSpeed(0);
                    if (frames==85) ScreenCapture.CaptureScreenshot(Path.Combine(path,"plan.png"));
                    return;
                }
                // Unity's test panel can also select the tree behind a button.
                selection.Unselect();
                if (trial.Routes!=null && planner.Order==null)
                    throw new InvalidOperationException("Missing pond dispatch plan");
                if (trial.PlanPond) tank.Reserve=new WaterReserve(planner.ProtectedWater);
                else trial.SubmitClearing(planner.Selection);
                Debug.Log($"GROVE selected {planner.Selection}");
                if (trial.PlanIgnition) Debug.Log($"GROVE light at {trial.SparkStep}");
                Start();
            }
            if (controls && grove==null)
            {
                if (!controls.Running)
                {
                    speed.ChangeSpeed(0);
                    if (frames==85) ScreenCapture.CaptureScreenshot(Path.Combine(path,"plan.png"));
                    return;
                }
                wet=true;
                unconfined=controls.OpenGround;
                drainDelay=controls.Delay;
                buckets=controls.Buckets;
                if (buckets!=null) Debug.Log($"GROVE crew {buckets.Name} height={buckets.Height}");
                Debug.Log($"GROVE plan open={unconfined} automatic={controls.Automatic}");
                Start();
            }
            if (exportQueued && speed.CurrentSpeed==0)
            {
                exportQueued=false;
                ExportCheckpoint();
                return;
            }
            view.Present(speed.CurrentSpeed,clock.TickIntervalInSeconds);
            if (trial.Pace==6 && grove.Tick>=600 && sequence==0)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"paced.png"));
                sequence++;
            }
            if (grove.Tick!=lastFilmStep && trial.CaptureFrame(grove.Tick))
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,$"film-{grove.Tick:D4}.png"));
                lastFilmStep=grove.Tick;
            }
            int preview=releaseTrialStart+(buckets==null ? 0 : buckets.PourSteps[2]);
            if (!trial.Film && (controls || trial.Sensor) && !trial.Record && !releaseShot &&
                releaseTrialStart>0 && grove.Tick>preview)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"release.png"));
                releaseShot=true;
            }
            if (trial.Record && Time.unscaledTime>=nextCapture)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,$"frame-{sequence++:D4}.png"));
                Debug.Log($"FIELD capture {sequence} {Time.unscaledTime:R} {grove.Tick}");
                nextCapture=Time.unscaledTime+.11f;
            }
            if (grove.Tick<trial.FinalStep) return;
            speed.ChangeSpeed(0);
            if (site.LivingPatch && cooldown==0) site.Report(grove.Fuel);
            if (site.LivingPatch && cooldown==6 && !trial.Record)
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"aftermath.png"));
            if (++cooldown<12 || (planner && !planner.Reviewed)) return;
#if RUNNER_DRILL
            if (panel && !panel.Reviewed) return;
#endif
            if (site.LivingPatch && trial.ExportAftermath)
            {
                if (speed.CurrentSpeed!=0) return;
                active=false;
                ticker.FinishFullTick();
                if (trial.PlanIgnition || trial.Continuing || trial.Routes!=null || trial.Runner) ExportForestResult();
                else ExportDamage();
            }
            if (site.LivingPatch || wet || trial.Pace!=1) { Finish(); return; }
            ResetTrial();
            wet=true;
            site=new GroveSite(entities,false);
            Start();
        }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Start()
    {
        var atmosphere=bundle.LoadAsset<ComputeShader>("Atmosphere");
        var exchange=bundle.LoadAsset<ComputeShader>("Grove");
        int count;
        if (loadedIncident!=null)
        {
            var (owners,prior,volume)=incident.Read(loadedIncident);
            var settling=trial.Forest ? bundle.LoadAsset<ComputeShader>("GroveFallout") : null;
            grove=GroveVolume.Resume(atmosphere,exchange,volume,settling);
            if (trial.Forest && (grove.Fallout==null || !grove.MatchesTerrain(site.ReadHeights(terrain,true),site.Datum)))
                throw new InvalidDataException("Saved forest terrain or ash mode changed");
            if (!grove.Directional || grove.Tick!=trial.IncidentStep || trial.Sensor!=(loadedOutlet!=null)) throw new InvalidDataException("Unexpected incident step or wind mode");
            count=site.BindIncident(grove.Fuel,owners,prior,trial.Harvested);
            if (trial.Continuing)
            {
                loadedPlan=null;
                Debug.Log("GROVE holding final recorded wind for continuation");
            }
            if (loadedOutlet!=null)
            {
                releaseTrialStart=PaidOutlet.Restore(loadedOutlet,tank.Id,drainDelay,grove.Tick);
                PrepareChannel(flooded:true);
                supplied=true;
                loadedOutlet=null;
                Debug.Log($"GROVE restored outlet {releaseTrialStart+drainDelay}");
            }
            loadedIncident=null;
            Debug.Log($"GROVE incident resumed at {grove.Tick}");
        }
        else
        {
            if (trial.Relief)
                grove=GroveVolume.WithTerrain(atmosphere,exchange,site.Extent,site.ReadHeights(terrain,trial.RidgePines),site.Datum);
            else if (trial.NativeWind) grove=GroveVolume.WithWind(atmosphere,exchange);
            else if (pending!=null) grove=GroveVolume.Resume(atmosphere,exchange,Convert.FromBase64String(pending));
            else grove=new GroveVolume(atmosphere,exchange);
            if (pending!=null) Debug.Log($"GROVE resumed at {grove.Tick}");
            bool native=trial.NativePines;
            count=scars==null ? site.Populate(grove.Fuel,native,pending!=null) :
                site.RestoreScars(grove.Fuel,scars);
        }
        if (scars!=null)
        {
            if (grove.Fuel[trial.Ignition]?.Damage!=PineDamage.Scorched)
                throw new InvalidDataException("Second fire needs the original scorched pine");
            Debug.Log($"GROVE second ignition {trial.Ignition}");
        }
        if (recording!=null)
        {
            if (grove.Fuel[trial.Ignition]==null)
                throw new InvalidDataException("The selected ignition tile has no pine");
            Debug.Log($"GROVE ignition tile {trial.Ignition}");
        }
        depths=new double[grove.Extent.Count];
        if (trial.TraceRoots) roots=new GroveRoots(path,entities,moisture,site);
        if (trial.Trace) trace=new GroveTrace(path,grove,depths,trial);
        if (trial.Ash)
        {
            ash=new GroveAshView(path,site,trial,soil,grove,bundle.LoadAsset<ComputeShader>("GroveFallout"));
            if (controls) controls.Ash=ash;
        }
        PrepareJobs();
        view=new GroveView(bundle,grove,site);
        elapsed=0;
        cooldown=0;
        active=!trial.Watch;
        speed.ChangeSpeed(active ? 3 : 0);
        Debug.Log($"STAND start wet={wet} pines={count}");
        Debug.Log($"GROVE pace {trial.Pace}");
    }

    public void Tick()
    {
        try
        {
            if (recovery!=null)
            {
                if (!recovered) recovered=recovery.Tick(traffic);
            }
            else if (active && grove.Tick<trial.FinalStep) Advance();
        }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Advance()
    {
        if (!phase.ParalleTicklIsFinished || phase.IsStartingParallelTick)
            throw new InvalidOperationException("Water map in use");
        if (WaitingForStart()) return;
        trace?.Collect();
        bool sampled=clearing!=null;
        if (sampled)
        {
            planner?.Waiting();
            bool hold=clearing.HoldClock(grove,traffic);
            if (clearing.Released) EndClearing();
            if (hold) return;
        }
        if (trial.BadwaterPool is bool badwater)
        {
            site.ObserveHostDeaths(grove.Tick);
            GrovePool.Observe(site,water,service,grove.Tick,badwater);
        }
        if (trial.Irrigation && grove.Tick==0)
            irrigation=new GroveIrrigation(site,grove.Fuel,water,service,tank,planner?.Order);
        // A dry continuation never recreates the temporary obstacles, issues
        // a second water order or assumes a previously wet tree is now dry.
        if (trial.FollowCrew && !DryForest())
            throw new InvalidDataException("Dry continuation encountered water or moist roots");
        irrigation?.Observe(grove.Tick);
        roots?.Observe(grove.Tick,grove.Fuel);
        ash?.SampleSources(grove.Tick,site,grove.Fuel,soil);
        if (wet && grove.Tick==0) PrepareChannel();
        if (buckets!=null)
        {
            var source=ChannelTile(ChannelLength);
            Debug.Log(FormattableString.Invariant($"GROVE inlet {grove.Tick} {WallHeight} {water.WaterDepth(source):R}"));
        }
        float contact=0;
        for(int i=0;i<depths.Length;i++)
        {
            if (grove.Fuel[i]==null) continue;
            var pos=site.Position(i);
            depths[i]=water.TryGetColumnFloor(pos,out int floor)
                ? Math.Clamp(water.WaterDepth(pos)-(pos.z-floor),0,1) : 0;
            if(i%site.Extent.Columns==7) contact+=(float)depths[i];
        }
        var flow=new Vector2(.85f,0);
        if (trial.NativeWind)
        {
            // Native particle force uses X and negated Y as Unity X and Z.
            var (d,strength)=recording==null ? (wind.WindDirection,wind.WindStrength) : recording.At(trial.WindStep(grove.Tick));
            flow=new Vector2(d.x,-d.y)*strength;
            view.SetWind(flow);
            Debug.Log(FormattableString.Invariant($"GROVE wind {grove.Tick} {d.x:R} {d.y:R} {strength:R} {flow.x:R} {flow.y:R}"));
        }
        bool defer=trace?.Defer==true;
        var watch=Stopwatch.StartNew();
        ReadOnlySpan<RootSupply> rooted=trial.RootWater ? roots.Supply : default;
        elapsed+=clock.TickIntervalInSeconds/trial.Pace;
        while (elapsed+1e-8>=TreeFuel.StepSeconds && grove.Tick<trial.FinalStep)
        {
            int spark=grove.Tick==trial.SparkStep ? trial.Ignition : -1;
#if RUNNER_DRILL
            // Light an actual tree on the original return path, one native
            // tick after the worker turned away in the delayed control.
            if (trial.Detour && grove.Tick==628) spark=262;
            // A new ignition in a different part of the grove. Only the
            // simulator sees its location and time before it catches.
            if (trial.Shift && grove.Tick==1200) spark=262;
            if (trial.Shift && grove.Tick==1600) spark=270;
#endif
            if (defer) grove.QueueStep(depths,flow,spark,rooted);
            else grove.Step(depths,flow,spark,rooted);
            elapsed-=TreeFuel.StepSeconds;
        }
        watch.Stop();
        trace?.Record(defer,watch.Elapsed.TotalMilliseconds);
        if (grove.Tick==trial.FinalStep || (trial.SaveIncident && grove.Tick==trial.IncidentStep)) trace?.Collect();
#if RUNNER_DRILL
        runner.Observe(grove.Tick,grove.Fuel,site);
#endif
        if (trial.Mortality) site.ApplyMortality(grove.Fuel,grove.Tick,trial.Fell);
        if (clearing?.CancelIfBurning(grove)==true) EndClearing();
        if (!sampled) traffic?.Observe(grove.Tick);
        ash?.Observe(grove.Tick);
        view.Capture(trial.Pace);
        if ((trial.SaveIncident && grove.Tick==trial.IncidentStep) ||
            (trial.SaveBucket && grove.Tick==GroveTrial.BucketStep))
        {
            active=false;
            speed.ChangeSpeed(0);
            exportQueued=true;
        }
        if (trial.Pace==6 && !wet && trial.Checkpoint>0 && grove.Tick==trial.Checkpoint)
        {
            speed.ChangeSpeed(0);
            pending=Convert.ToBase64String(grove.Capture());
            exportQueued=trial.ExportCheckpoint;
            if (exportQueued) active=false;
            Debug.Log($"GROVE checkpoint ready at {grove.Tick}");
        }
        else if (pending!=null) pending=null;
        double spent=0,far=0;
        int burning=0;
        bool threatened=false;
        for(int i=0;i<depths.Length;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null) continue;
            if (tree.Rate>0)
            {
                burning++;
                if (i%site.Extent.Columns==7) threatened=true;
            }
            spent+=tree.Spent;
            if(i%site.Extent.Columns>=site.Extent.Columns/2) far+=tree.Spent;
        }
        Debug.Log(FormattableString.Invariant($"STAND data {wet} {grove.Tick} {contact:F6} {burning} {spent:F6} {far:F6} {watch.Elapsed.TotalMilliseconds:F3}"));
#if RUNNER_DRILL
        if (panel) panel.Observe(site,grove.Fuel,0,burning,runner.North ? traffic.AtNorth : traffic.AtFlag,grove.Tick==trial.FinalStep);
#endif
        irrigation?.ReportFire(burning);
        planner?.Observe(grove,burning,traffic?.AtFlag ?? 0,roots);
        if (grove.Tick==2000 && trial.NativeWind) site.ReportCutoff(grove.Fuel);
        if (!wet) return;
        bool request=controls ? controls.Observe(grove.Tick,grove.Fuel,burning,contact/5,threatened) : threatened;
        if ((trial.Sensor || controls) && releaseTrialStart==0)
        {
            if (!request) return;
            releaseTrialStart=grove.Tick;
            if (!controls || !controls.Manual) Debug.Log($"GROVE sensor {grove.Tick} delay={drainDelay}");
        }
        int start=releaseTrialStart==0 ? 144 : releaseTrialStart;
        if (grove.Tick==start)
        {
            if (tank!=null && !tank.TrySupply(ChannelLength))
            {
                if (controls) controls.Denied();
                return;
            }
            supplied=true;
            if (controls) controls.ConfirmRelease();
            if (buckets==null)
            {
                float depth=releaseTrialStart==0 ? .25f : 1f;
                for(int y=1;y<=ChannelLength;y++) service.AddCleanWater(ChannelTile(y),depth);
            }
        }
        if (supplied && buckets!=null)
        {
            // Scripted arrivals only. One native water tile per five goods
            // from the single withdrawal. Pour at the near end every time.
            for (int i=0;i<buckets.PourSteps.Length;i++)
            {
                if (grove.Tick!=start+buckets.PourSteps[i]) continue;
                service.AddCleanWater(ChannelTile(ChannelLength),1f);
                Debug.Log($"GROVE bucket {grove.Tick} {i+1}");
            }
        }
        // Default to twelve seconds of retention. Zero leaves the outlet closed.
        if (supplied && !unconfined && releaseTrialStart!=0 && drainDelay!=0 && grove.Tick==start+drainDelay)
        {
            var gate=ChannelTile(site.LivingPatch ? ChannelLength+1 : 0);
            for (int z=WallHeight-1;z>=0;z--)
                service.RemoveFullObstacle(gate+Vector3Int.forward*z);
            Debug.Log($"GROVE opened {grove.Tick}");
        }
    }

    private int ChannelLength => site.LivingPatch ? 6 : 4;
    private Vector3Int ChannelTile(int y) => site.Position(7+y*GroveFuel.Width);

    private void PrepareChannel(bool flooded=false)
    {
        // Validate exactly the cells used by the channel. The living fixture
        // drops a level just beyond the downstream corner.
        for(int y=0;y<=ChannelLength+1;y++)
        {
            if (y==0 || y>ChannelLength)
            {
                RequireDry(ChannelTile(y));
                continue;
            }
            if (flooded)
            {
                // The game restores water. Only reconstruct the temporary
                // obstacle geometry in a freshly loaded fixture.
                var tile=ChannelTile(y);
                if (!water.TryGetColumnFloor(tile,out int floor) || floor!=tile.z || water.WaterDepth(tile)<.9f)
                    throw new InvalidDataException($"Missing native flood at {tile}");
            }
            else RequireDry(ChannelTile(y));
            RequireDry(ChannelTile(y)+Vector3Int.left);
            RequireDry(ChannelTile(y)+Vector3Int.right);
        }
        if (unconfined) return;
        for (int z=0;z<WallHeight;z++)
        {
            var level=Vector3Int.forward*z; // native map elevation, not Unity world Y
            for(int y=1;y<=ChannelLength;y++)
            {
                service.AddFullObstacle(ChannelTile(y)+level+Vector3Int.left);
                service.AddFullObstacle(ChannelTile(y)+level+Vector3Int.right);
            }
            service.AddFullObstacle(ChannelTile(0)+level);
            service.AddFullObstacle(ChannelTile(ChannelLength+1)+level);
        }
    }

    private void RequireDry(Vector3Int p)
    {
        if(!water.TryGetColumnFloor(p,out int floor) || floor!=p.z ||
            water.ColumnCeiling(p)<p.z+Math.Max(2,WallHeight+1) || water.WaterDepth(p)>0)
            throw new InvalidOperationException($"Not a dry flat site at {p}");
    }

    private void ResetTrial()
    {
        active=false;
        ash?.Dispose();
        ash=null;
        EndClearing();
        recovery?.Dispose();
        recovery=null;
        traffic?.Dispose();
        traffic=null;
        roots?.Dispose();
        roots=null;
        irrigation=null;
        trace?.Dispose();
        trace=null;
        view?.Dispose();
        view=null;
        grove?.Dispose();
        grove=null;
    }

    private void Finish()
    {
        speed.ChangeSpeed(0);
        Dispose();
        Debug.Log("STAND done");
#if FOREST_DRILL
        Application.Quit();
#endif
    }

    public void Dispose()
    {
        finished=true;
#if RUNNER_DRILL
        if (panel) UnityEngine.Object.Destroy(panel.gameObject);
#endif
        if (planner) UnityEngine.Object.Destroy(planner.gameObject);
        if (controls) UnityEngine.Object.Destroy(controls.gameObject);
        ResetTrial();
        if(bundle) bundle.Unload(true);
        bundle=null;
    }
}
