using System;
using System.IO;
using Bindito.Core;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.TickSystem;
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
    ITickableSingletonService phase, ISingletonLoader saves,
    WindService wind, Ticker ticker, GameSaver gameSaver) : ILoadableSingleton, ISaveableSingleton, ITickableSingleton, IUpdatableSingleton, IDisposable
{
    private readonly string path = Environment.GetEnvironmentVariable("FIELD_DIR");
    private readonly double[] depths = new double[GroveFuel.Count];
    private AssetBundle bundle;
    private GroveVolume grove;
    private GroveView view;
    private GroveSite site;
    private GroveControls controls;
    private GroveTank tank;
    private bool mortality, unconfined, nativeWind;
    private int finalStep;
    private bool active, wet, finished;
    private int frames, cooldown, sequence;
    private float nextCapture;
    private bool record;
    private int releaseTrialStart;
    private int drainDelay=480;
    private double elapsed;
    private int pace=1;

    private static readonly SingletonKey Section = new("WildfireGroveResearch");
    private static readonly PropertyKey<string> Payload = new("PacedDryV1");
    private static readonly PropertyKey<string> Scars = new("LivingScarsV1");
    private string pending, scars;
    private int checkpoint;
    private bool exportQueued;
    private int ignition=67;

    public void Load()
    {
        if (loader.LoadedSave?.SaveName=="QA-Grove44-Disposable" && !string.IsNullOrEmpty(path) &&
            saves.TryGetSingleton(Section, out var state))
        {
            if (state.Has(Payload)) pending=state.Get(Payload);
            if (state.Has(Scars)) scars=state.Get(Scars);
        }
    }

    public void Save(ISingletonSaver saver)
    {
        // Capture only prebuilt payloads. Never read GPU buffers in a
        // background serializer. Preserve any pending load before initialization.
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
                bool repeat=File.Exists(Path.Combine(path,"second-fire"));
                bool verify=File.Exists(Path.Combine(path,"verify-scars"));
                if (repeat && (scars==null || verify || pending!=null))
                    throw new InvalidDataException("Expected an aftermath for the second fire");
                if (!repeat && (scars!=null || verify))
                {
                    if (pending!=null || scars==null) throw new InvalidDataException("Expected only a completed living fire");
                    var review=new GroveSite(entities,true);
                    var fuel=new GroveFuel();
                    review.RestoreScars(fuel,scars);
                    review.Report(fuel);
                    Finish();
                    return;
                }
                bundle=AssetBundle.LoadFromFile(Path.Combine(path,"field"));
                record=File.Exists(Path.Combine(path,"record"));
                releaseTrialStart=Environment.GetEnvironmentVariable("GROVE_RELEASE") switch
                {
                    "early" => 144,
                    "late" => 312,
                    null => 0,
                    _ => throw new InvalidDataException("Expected early or late for GROVE_RELEASE")
                };
                wet=releaseTrialStart!=0;
                if (File.Exists(Path.Combine(path,"paced")))
                {
                    if (record) throw new InvalidDataException("Pacing benchmark requires an unrecorded run");
                    pace=6;
                    if (!wet && File.Exists(Path.Combine(path,"checkpoint"))) checkpoint=312;
                }
                if (pending!=null && (pace!=6 || wet))
                    throw new InvalidDataException("A saved paced grove needs the dry paced fixture");
                bool patch=File.Exists(Path.Combine(path,"living-patch"));
                nativeWind=File.Exists(Path.Combine(path,"native-wind"));
                if (nativeWind && !patch) throw new InvalidDataException("Native wind needs a living patch");
                mortality=File.Exists(Path.Combine(path,"apply-mortality"));
                if (mortality && !patch) throw new InvalidDataException("Mortality needs the living patch");
                if (patch && (wet || checkpoint!=0 || pending!=null))
                    throw new InvalidDataException("Living patch needs a fresh run without channel or checkpoint");
                bool channel=File.Exists(Path.Combine(path,"patch-channel"));
                unconfined=File.Exists(Path.Combine(path,"patch-spill"));
                if (channel && unconfined) throw new InvalidDataException("Choose one water treatment");
                if (channel || unconfined)
                {
                    if (!patch || pace!=1) throw new InvalidDataException("Expected fast living patch");
                    releaseTrialStart=960;
                    wet=true;
                }
                bool interactive=File.Exists(Path.Combine(path,"interactive"));
                string reserve=Path.Combine(path,"tank-reserve");
                if (File.Exists(reserve))
                {
                    if ((!channel && !interactive) || !mortality) throw new InvalidDataException("Expected a living flood trial with mortality");
                    tank=new GroveTank(entities,reserve);
                }
                string schedule=Path.Combine(path,"gate.csv");
                if (File.Exists(schedule))
                {
                    if (!channel) throw new InvalidDataException("Gate replay needs patch-channel");
                    var times=File.ReadAllText(schedule).Trim().Split(',');
                    if (times.Length!=2 || !int.TryParse(times[0],out releaseTrialStart) ||
                        !int.TryParse(times[1],out drainDelay) ||
                        releaseTrialStart<24 || releaseTrialStart>=4800 || releaseTrialStart%24!=0 ||
                        drainDelay<0 || drainDelay%24!=0 || drainDelay>4800-releaseTrialStart)
                        throw new InvalidDataException("Expected release step and drain delay in multiples of 24. Zero delay keeps the outlet shut.");
                    Debug.Log($"GROVE gate {releaseTrialStart} delay={drainDelay}");
                }
                if (repeat)
                {
                    if (!mortality || wet || pace!=1 || interactive ||
                        !File.Exists(Path.Combine(path,"export-scars")))
                        throw new InvalidDataException("Expected a dry living patch and damage export for second fire");
                    ignition=23;
                }
                finalStep=patch ? 4800 : 2400;
                site=new GroveSite(entities,patch);
                var center=site.Center;
                camera.RestoreState(new CameraState(center+new Vector3(0,-1,-1),-1.75f,0,58));
                if (interactive)
                {
                    if (!patch || !mortality || wet || pace!=1)
                        throw new InvalidDataException("Interactive trial needs fresh, fast living patch with mortality and no water markers");
                    controls=new GameObject("Wildfire trial controls").AddComponent<GroveControls>();
                    controls.Configure(site,tank);
                }
                else Start();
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
                if (controls.Hold) drainDelay=0;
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
            if (pace==6 && grove.Tick>=600 && sequence==0)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"paced.png"));
                sequence++;
            }
            if (controls && !record && sequence==0 && releaseTrialStart>0 && grove.Tick>releaseTrialStart)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"release.png"));
                sequence++;
            }
            if (record && Time.unscaledTime>=nextCapture)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,$"frame-{sequence++:D4}.png"));
                Debug.Log($"FIELD capture {sequence} {Time.unscaledTime:R} {grove.Tick}");
                nextCapture=Time.unscaledTime+.11f;
            }
            if (grove.Tick<finalStep) return;
            speed.ChangeSpeed(0);
            if (site.LivingPatch && cooldown==0) site.Report(grove.Fuel);
            if (site.LivingPatch && cooldown==6 && !record)
                ScreenCapture.CaptureScreenshot(Path.Combine(path,"aftermath.png"));
            if (++cooldown<12) return;
            if (site.LivingPatch && File.Exists(Path.Combine(path,"export-aftermath")))
            {
                if (speed.CurrentSpeed!=0) return;
                active=false;
                ticker.FinishFullTick();
                if (mortality && File.Exists(Path.Combine(path,"export-scars")))
                    scars=site.CaptureScars(grove.Fuel);
                WriteArchive("aftermath.timber");
            }
            if (site.LivingPatch || wet || pace!=1) { Finish(); return; }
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
        if (nativeWind) grove=GroveVolume.WithWind(atmosphere,exchange);
        else if (pending!=null) grove=GroveVolume.Resume(atmosphere,exchange,Convert.FromBase64String(pending));
        else grove=new GroveVolume(atmosphere,exchange);
        if (pending!=null) Debug.Log($"GROVE resumed at {grove.Tick}");
        bool native=site.LivingPatch || File.Exists(Path.Combine(path,"native-pines"));
        int count=scars==null ? site.Populate(grove.Fuel,native,pending!=null) :
            site.RestoreScars(grove.Fuel,scars);
        if (scars!=null)
        {
            if (grove.Fuel[ignition]?.Damage!=PineDamage.Scorched)
                throw new InvalidDataException("Second fire needs the original scorched pine");
            Debug.Log($"GROVE second ignition {ignition}");
        }
        view=new GroveView(bundle,grove,site.Center);
        elapsed=0;
        cooldown=0;
        active=true;
        speed.ChangeSpeed(3);
        Debug.Log($"STAND start wet={wet} pines={count}");
        Debug.Log($"GROVE pace {pace}");
    }

    public void Tick()
    {
        if (!active || grove.Tick>=finalStep) return;
        try { Advance(); }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Advance()
    {
        if (!phase.ParalleTicklIsFinished || phase.IsStartingParallelTick)
            throw new InvalidOperationException("Water map in use");
        if (wet && grove.Tick==0) PrepareChannel();
        float contact=0;
        for(int i=0;i<GroveFuel.Count;i++)
        {
            if (grove.Fuel[i]==null) continue;
            var pos=site.Position(i);
            depths[i]=water.TryGetColumnFloor(pos,out int floor)
                ? Math.Clamp(water.WaterDepth(pos)-(pos.z-floor),0,1) : 0;
            if(i%16==7) contact+=(float)depths[i];
        }
        var flow=new Vector2(.85f,0);
        if (nativeWind)
        {
            // Native particle force uses X and negated Y as Unity X and Z.
            var d=wind.WindDirection;
            flow=new Vector2(d.x,-d.y)*wind.WindStrength;
            view.SetWind(flow);
            Debug.Log(FormattableString.Invariant($"GROVE wind {grove.Tick} {d.x:R} {d.y:R} {wind.WindStrength:R} {flow.x:R} {flow.y:R}"));
        }
        var watch=Stopwatch.StartNew();
        elapsed+=clock.TickIntervalInSeconds/pace;
        while (elapsed+1e-8>=TreeFuel.StepSeconds && grove.Tick<finalStep)
        {
            grove.Step(depths,flow,grove.Tick==40 ? ignition : -1);
            elapsed-=TreeFuel.StepSeconds;
        }
        watch.Stop();
        if (mortality) site.ApplyMortality(grove.Fuel,grove.Tick);
        view.Capture(pace);
        if (pace==6 && !wet && checkpoint>0 && grove.Tick==checkpoint)
        {
            speed.ChangeSpeed(0);
            pending=Convert.ToBase64String(grove.Capture());
            exportQueued=File.Exists(Path.Combine(path,"export-checkpoint"));
            if (exportQueued) active=false;
            Debug.Log($"GROVE checkpoint ready at {grove.Tick}");
        }
        else if (pending!=null) pending=null;
        double spent=0,far=0;
        int burning=0;
        for(int i=0;i<GroveFuel.Count;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null) continue;
            if(tree.Rate>0) burning++;
            spent+=tree.Spent;
            if(i%16>7) far+=tree.Spent;
        }
        Debug.Log(FormattableString.Invariant($"STAND data {wet} {grove.Tick} {contact:F6} {burning} {spent:F6} {far:F6} {watch.Elapsed.TotalMilliseconds:F3}"));
        if (!wet) return;
        if (controls)
        {
            if (controls.Observe(grove.Tick,grove.Fuel,burning,contact/5)) releaseTrialStart=grove.Tick;
            if (releaseTrialStart==0) return;
        }
        int start=releaseTrialStart==0 ? 144 : releaseTrialStart;
        if (grove.Tick==start)
        {
            if (tank!=null && !tank.TrySupply(ChannelLength))
            {
                if (controls) controls.Denied();
                return;
            }
            if (controls) controls.ConfirmRelease();
            float depth=releaseTrialStart==0 ? .25f : 1f;
            for(int y=1;y<=ChannelLength;y++) service.AddCleanWater(ChannelTile(y),depth);
        }
        // Default to twelve seconds of retention. Zero leaves the outlet closed.
        if (!unconfined && releaseTrialStart!=0 && drainDelay!=0 && grove.Tick==start+drainDelay)
            service.RemoveFullObstacle(ChannelTile(site.LivingPatch ? ChannelLength+1 : 0));
    }

    private void ExportCheckpoint()
    {
        ticker.FinishFullTick();
        if (pending==null || grove.Tick!=checkpoint)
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

    private void PrepareChannel()
    {
        // Validate exactly the cells used by the channel. The living fixture
        // drops a level just beyond the downstream corner.
        for(int y=0;y<=ChannelLength+1;y++)
        {
            RequireDry(ChannelTile(y));
            if(y==0 || y>ChannelLength) continue;
            RequireDry(ChannelTile(y)+Vector3Int.left);
            RequireDry(ChannelTile(y)+Vector3Int.right);
        }
        if (unconfined) return;
        for(int y=1;y<=ChannelLength;y++)
        {
            service.AddFullObstacle(ChannelTile(y)+Vector3Int.left);
            service.AddFullObstacle(ChannelTile(y)+Vector3Int.right);
        }
        service.AddFullObstacle(ChannelTile(0));
        service.AddFullObstacle(ChannelTile(ChannelLength+1));
    }

    private void RequireDry(Vector3Int p)
    {
        if(!water.TryGetColumnFloor(p,out int floor) || floor!=p.z ||
            water.ColumnCeiling(p)<p.z+2 || water.WaterDepth(p)>0)
            throw new InvalidOperationException($"Not a dry flat site at {p}");
    }

    private void ResetTrial()
    {
        active=false;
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
        if (controls) UnityEngine.Object.Destroy(controls.gameObject);
        ResetTrial();
        if(bundle) bundle.Unload(true);
        bundle=null;
    }
}
