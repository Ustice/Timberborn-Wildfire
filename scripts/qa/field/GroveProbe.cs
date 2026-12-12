using System;
using System.IO;
using Bindito.Core;
using Timberborn.CameraSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.Forestry;
using Timberborn.SingletonSystem;
using Timberborn.SoilContaminationSystem;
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
public sealed class GroveProbe(GameLoader loader, SpeedManager speed, CameraService camera,
    ITickService clock, EntityRegistry entities, IThreadSafeWaterMap water, IWaterService service,
    ITickableSingletonService phase, ISingletonLoader saves, TreeCuttingArea cutting,
    ISoilContaminationService soil, ITerrainService terrain, WindService wind, Ticker ticker, GameSaver gameSaver, CharacterPopulation population) : ILoadableSingleton, ISaveableSingleton, ITickableSingleton, IUpdatableSingleton, IDisposable
{
    private readonly string path = Environment.GetEnvironmentVariable("FIELD_DIR");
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
    private GroveTraffic traffic;
    private GroveClearing clearing;
    private GroveAshView ash;
    private bool active, wet, finished;
    private int frames, cooldown, sequence, lastFilmStep;
    private float nextCapture;
    private int releaseTrialStart;
    private int drainDelay, waiting;
    private bool supplied, releaseShot;
    private double elapsed;

    private static readonly SingletonKey Section = new("WildfireGroveResearch");
    private static readonly PropertyKey<string> Payload = new("PacedDryV1");
    private static readonly PropertyKey<string> Ground = new("GroundAshV1");
    private string ground;
    private static readonly PropertyKey<string> Scars = new("LivingScarsV1");
    private static readonly PropertyKey<string> Incident = new("LivingWindV1");
    private static readonly PropertyKey<string> Outlet = new("PaidOutletV1");
    private string pending, scars, loadedIncident, loadedOutlet;
    private GroveIncident incident;
    private bool captureIncident;
    private bool exportQueued;

    public void Load()
    {
        if (loader.LoadedSave?.SaveName=="QA-Grove44-Disposable" && !string.IsNullOrEmpty(path) &&
            saves.TryGetSingleton(Section, out var state))
        {
            if (state.Has(Payload)) pending=state.Get(Payload);
            if (state.Has(Ground)) ground=state.Get(Ground);
            if (state.Has(Scars)) scars=state.Get(Scars);
            if (state.Has(Incident)) loadedIncident=state.Get(Incident);
            if (state.Has(Outlet)) loadedOutlet=state.Get(Outlet);
        }
    }

    public void Save(ISingletonSaver saver)
    {
        // This disposable export exercises capture in the host serializer.
        // The incident refuses to call the GPU outside the owner thread.
        if (captureIncident)
        {
            var timer=Stopwatch.StartNew();
            string gate=null;
            if (trial.Sensor)
            {
                if (!supplied) throw new InvalidOperationException("Cannot export an unpaid flood");
                gate=PaidOutlet.Capture(tank.Id,releaseTrialStart,drainDelay,grove.Tick);
            }
            string payload=incident.Capture(site.Owners,grove.Capture);
            if (gate!=null) saver.GetSingleton(Section).Set(Outlet,gate);
            saver.GetSingleton(Section).Set(Incident,payload);
            Debug.Log($"GROVE incident captured in Save at {grove.Tick} ms={timer.Elapsed.TotalMilliseconds:F3}");
            return;
        }
        if (loadedOutlet!=null) saver.GetSingleton(Section).Set(Outlet,loadedOutlet);
        if (loadedIncident!=null) saver.GetSingleton(Section).Set(Incident,loadedIncident);
        if (ground!=null) saver.GetSingleton(Section).Set(Ground,ground);
        if (scars!=null) saver.GetSingleton(Section).Set(Scars,scars);
        if (pending!=null) saver.GetSingleton(Section).Set(Payload,pending);
    }

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName != "QA-Grove44-Disposable" || string.IsNullOrEmpty(path)) return;
        try
        {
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
                    Finish();
                    return;
                }
                trial=new GroveTrial(path,Environment.GetEnvironmentVariable("GROVE_RELEASE"),pending!=null,repeat);
                if (trial.SaveIncident) incident=new GroveIncident(trial.Recording,trial.OffsetTicks);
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
                var focus=trial.RidgeFilm || trial.PlanBreak ? new Vector3(-1,-1,-2.25f) : new Vector3(0,-1,-1);
                camera.RestoreState(new CameraState(center+focus,trial.Forest ? -.85f : -1.75f,0,58));
                if (trial.PlanBreak)
                {
                    planner=new GameObject("Wildfire clearing plan").AddComponent<GroveBreakControls>();
                    planner.Configure(site,trial,recording);
                }
                else if (trial.Interactive)
                {
                    controls=new GameObject("Wildfire trial controls").AddComponent<GroveControls>();
                    controls.Configure(site,tank,trial);
                }
                else Start();
            }
            if (planner && grove==null)
            {
                if (!planner.Submitted)
                {
                    speed.ChangeSpeed(0);
                    if (frames==85) ScreenCapture.CaptureScreenshot(Path.Combine(path,"plan.png"));
                    return;
                }
                trial.SubmitClearing(planner.Selection);
                Debug.Log($"GROVE selected {planner.Selection}");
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
            if (site.LivingPatch && trial.ExportAftermath)
            {
                if (speed.CurrentSpeed!=0) return;
                active=false;
                ticker.FinishFullTick();
                if (trial.Mortality && trial.ExportScars)
                    scars=site.CaptureScars(grove.Fuel);
                if (ash!=null && scars!=null)
                {
                    if (ground!=null) throw new InvalidOperationException("Cannot overwrite prior deposits");
                    ground=ash.Capture(grove.Tick).Encode();
                }
                WriteArchive("aftermath.timber");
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
            var (owners,volume)=incident.Read(loadedIncident);
            grove=GroveVolume.Resume(atmosphere,exchange,volume);
            if (!grove.Directional || grove.Tick!=trial.IncidentStep || trial.Sensor!=(loadedOutlet!=null)) throw new InvalidDataException("Unexpected incident step or wind mode");
            count=site.BindIncident(grove.Fuel,owners);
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
        if (trial.Trace) trace=new GroveTrace(path,grove,depths,trial);
        if (trial.Ash)
        {
            ash=new GroveAshView(path,site,trial,soil,grove,bundle.LoadAsset<ComputeShader>("GroveFallout"));
            if (controls) controls.Ash=ash;
        }
        if (trial.Traffic) traffic=new GroveTraffic(path,population,entities,site);
        if (trial.ClearTiles is { Length: >0 }) clearing=new GroveClearing(cutting,entities,site,trial.ClearTiles,trial.PreparationTicks);
        view=new GroveView(bundle,grove,site);
        elapsed=0;
        cooldown=0;
        active=true;
        speed.ChangeSpeed(3);
        Debug.Log($"STAND start wet={wet} pines={count}");
        Debug.Log($"GROVE pace {trial.Pace}");
    }

    public void Tick()
    {
        if (!active || grove.Tick>=trial.FinalStep) return;
        try { Advance(); }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Advance()
    {
        if (!phase.ParalleTicklIsFinished || phase.IsStartingParallelTick)
            throw new InvalidOperationException("Water map in use");
        // Keep the original cohort and fuel fixed while the host advances to
        // the desired weather window. No solver or water edits during the wait.
        if (waiting>0)
        {
            if (--waiting==0) Debug.Log($"GROVE waited {trial.OffsetTicks}");
            return;
        }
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
            var (d,strength)=recording==null ? (wind.WindDirection,wind.WindStrength) : recording.At(grove.Tick);
            flow=new Vector2(d.x,-d.y)*strength;
            view.SetWind(flow);
            Debug.Log(FormattableString.Invariant($"GROVE wind {grove.Tick} {d.x:R} {d.y:R} {strength:R} {flow.x:R} {flow.y:R}"));
        }
        bool defer=trace?.Defer==true;
        var watch=Stopwatch.StartNew();
        elapsed+=clock.TickIntervalInSeconds/trial.Pace;
        while (elapsed+1e-8>=TreeFuel.StepSeconds && grove.Tick<trial.FinalStep)
        {
            int spark=grove.Tick==40 ? trial.Ignition : -1;
            if (defer) grove.QueueStep(depths,flow,spark);
            else grove.Step(depths,flow,spark);
            elapsed-=TreeFuel.StepSeconds;
        }
        watch.Stop();
        trace?.Record(defer,watch.Elapsed.TotalMilliseconds);
        if (grove.Tick==trial.FinalStep) trace?.Collect();
        if (trial.Mortality) site.ApplyMortality(grove.Fuel,grove.Tick,trial.Fell);
        if (clearing?.CancelIfBurning(grove)==true) EndClearing();
        if (!sampled) traffic?.Observe(grove.Tick);
        ash?.Observe(grove.Tick);
        view.Capture(trial.Pace);
        if (trial.SaveIncident && grove.Tick==trial.IncidentStep)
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
        planner?.Observe(grove, burning);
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

    private void ExportCheckpoint()
    {
        ticker.FinishFullTick();
        if (trial.SaveIncident)
        {
            if (grove.Tick!=trial.IncidentStep) throw new InvalidOperationException("Incident moved before export");
            captureIncident=true;
            try { WriteArchive("incident.timber"); }
            finally { captureIncident=false; }
            Finish();
            return;
        }
        if (pending==null || grove.Tick!=trial.Checkpoint)
            throw new InvalidOperationException("Grove moved before export");
        WriteArchive("checkpoint.timber");
        Finish();
    }

    private void WriteArchive(string name)
    {
        string target=Path.Combine(path,name);
        using (var stream=new FileStream(target+".partial",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            gameSaver.SaveWithoutFinishingTick(stream);
        File.Move(target+".partial",target);
        Debug.Log($"GROVE exported at {grove.Tick}");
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

    private void EndClearing()
    {
        clearing?.Dispose();
        clearing=null;
    }

    private void ResetTrial()
    {
        active=false;
        ash?.Dispose();
        ash=null;
        EndClearing();
        traffic?.Dispose();
        traffic=null;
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
    }

    public void Dispose()
    {
        finished=true;
        if (planner) UnityEngine.Object.Destroy(planner.gameObject);
        if (controls) UnityEngine.Object.Destroy(controls.gameObject);
        ResetTrial();
        if(bundle) bundle.Unload(true);
        bundle=null;
    }
}
