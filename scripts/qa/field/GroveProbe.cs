using System;
using System.IO;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.TemplateSystem;
using Timberborn.WaterSystem;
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
    Ticker ticker, GameSaver gameSaver) : ILoadableSingleton, ISaveableSingleton, ITickableSingleton, IUpdatableSingleton, IDisposable
{
    private readonly string path = Environment.GetEnvironmentVariable("FIELD_DIR");
    private readonly double[] depths = new double[GroveFuel.Count];
    private AssetBundle bundle;
    private GroveVolume grove;
    private GroveView view;
    private bool active, wet, finished;
    private int frames, cooldown, sequence;
    private float nextCapture;
    private bool record;
    private int releaseTrialStart;
    private double elapsed;
    private int pace=1;

    private static readonly SingletonKey Section = new("WildfireGroveResearch");
    private static readonly PropertyKey<string> Payload = new("PacedDryV1");
    private string pending;
    private int checkpoint;
    private bool exportQueued;

    public void Load()
    {
        if (loader.LoadedSave?.SaveName=="QA-Grove44-Disposable" && !string.IsNullOrEmpty(path) &&
            saves.TryGetSingleton(Section, out var state) && state.Has(Payload))
            pending=state.Get(Payload);
    }

    public void Save(ISingletonSaver saver)
    {
        // Capture only the paced dry fixture. Never read GPU buffers in a
        // background serializer. Preserve any pending load before initialization.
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
                camera.RestoreState(new CameraState(new Vector3(24,5,3),-1.75f,0,58));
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
            if (record && Time.unscaledTime>=nextCapture)
            {
                ScreenCapture.CaptureScreenshot(Path.Combine(path,$"frame-{sequence++:D4}.png"));
                Debug.Log($"FIELD capture {sequence} {Time.unscaledTime:R} {grove.Tick}");
                nextCapture=Time.unscaledTime+.11f;
            }
            if (grove.Tick<2400) return;
            speed.ChangeSpeed(0);
            if (++cooldown<12) return;
            if (wet || pace!=1) { Finish(); return; }
            ResetTrial();
            wet=true;
            Start();
        }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Start()
    {
        var atmosphere=bundle.LoadAsset<ComputeShader>("Atmosphere");
        var exchange=bundle.LoadAsset<ComputeShader>("Grove");
        grove=pending==null ? new GroveVolume(atmosphere,exchange) :
            GroveVolume.Resume(atmosphere,exchange,Convert.FromBase64String(pending));
        if (pending!=null) Debug.Log($"GROVE resumed at {grove.Tick}");
        bool native=File.Exists(Path.Combine(path,"native-pines"));
        int count=0, dead=0, growing=0;
        double initialFuel=0;
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview || entity.GetComponent<TemplateSpec>().TemplateName!="Pine") continue;
            var c=block.Coordinates;
            if (c.x<17 || c.x>30 || c.y<1 || c.y>6 || c.z!=4) continue;
            if (pending==null && native)
            {
                var growable=entity.GetComponent<Growable>();
                var living=entity.GetComponent<LivingNaturalResource>();
                float growth=growable.IsGrown ? 1f : growable.GrowthProgress;
                var state=TreeFuel.InitialPine(growth,living.IsDead);
                grove.Fuel.Restore(c.x-16,c.y,state);
                if (living.IsDead) dead++;
                if (growth<1) growing++;
                initialFuel+=state.Remaining;
            }
            else if (pending==null) grove.Fuel.Plant(c.x-16,c.y);
            else if (grove.Fuel[c.x-16+c.y*GroveFuel.Width]==null)
                throw new InvalidDataException("Saved pine layout changed");
            count++;
        }
        if (count!=47 || grove.Fuel[67]==null) throw new InvalidDataException($"Expected 47 pines with ignition tile. Found {count}.");
        if (native && pending==null)
            Debug.Log($"GROVE native dead={dead} immature={growing} fuel={initialFuel:F6}");
        view=new GroveView(bundle,grove);
        elapsed=0;
        cooldown=0;
        active=true;
        speed.ChangeSpeed(3);
        Debug.Log($"STAND start wet={wet} pines={count}");
        Debug.Log($"GROVE pace {pace}");
    }

    public void Tick()
    {
        if (!active || grove.Tick>=2400) return;
        try { Advance(); }
        catch (Exception error) { Debug.LogException(error); Finish(); }
    }

    private void Advance()
    {
        if (!phase.ParalleTicklIsFinished || phase.IsStartingParallelTick)
            throw new InvalidOperationException("Water map in use");
        if (wet && grove.Tick==0) Enclose();
        float contact=0;
        for(int i=0;i<GroveFuel.Count;i++)
        {
            if (grove.Fuel[i]==null) continue;
            var pos=new Vector3Int(16+i%16,i/16,4);
            depths[i]=water.TryGetColumnFloor(pos,out int floor)
                ? Math.Clamp(water.WaterDepth(pos)-(4-floor),0,1) : 0;
            if(i%16==7) contact+=(float)depths[i];
        }
        var watch=Stopwatch.StartNew();
        elapsed+=clock.TickIntervalInSeconds/pace;
        while (elapsed+1e-8>=TreeFuel.StepSeconds && grove.Tick<2400)
        {
            grove.Step(depths,.85f,grove.Tick==40 ? 67 : -1);
            elapsed-=TreeFuel.StepSeconds;
        }
        watch.Stop();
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
        int start=releaseTrialStart==0 ? 144 : releaseTrialStart;
        if (grove.Tick==start)
        {
            float depth=releaseTrialStart==0 ? .25f : 1f;
            for(int y=1;y<=4;y++) service.AddCleanWater(new Vector3Int(23,y,4),depth);
        }
        // Open the end of the channel at the map edge after 12 seconds.
        if (releaseTrialStart!=0 && grove.Tick==start+480)
            service.RemoveFullObstacle(new Vector3Int(23,0,4));
    }

    private void ExportCheckpoint()
    {
        ticker.FinishFullTick();
        if (pending==null || grove.Tick!=checkpoint)
            throw new InvalidOperationException("Grove moved before export");
        string target=Path.Combine(path,"checkpoint.timber");
        using (var stream=new FileStream(target+".partial",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            gameSaver.SaveWithoutFinishingTick(stream);
        File.Move(target+".partial",target);
        Debug.Log($"GROVE exported at {grove.Tick}");
        Finish();
    }

    private void Enclose()
    {
        for(int y=0;y<=5;y++)
        for(int x=22;x<=24;x++)
        {
            var p=new Vector3Int(x,y,4);
            if(!water.TryGetColumnFloor(p,out int floor) || floor!=4 ||
                water.ColumnCeiling(p)<6 || water.WaterDepth(p)>0)
                throw new InvalidOperationException($"Not a dry flat site at {p}");
        }
        for(int y=1;y<=4;y++)
        {
            service.AddFullObstacle(new Vector3Int(22,y,4));
            service.AddFullObstacle(new Vector3Int(24,y,4));
        }
        service.AddFullObstacle(new Vector3Int(23,0,4));
        service.AddFullObstacle(new Vector3Int(23,5,4));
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
        ResetTrial();
        if(bundle) bundle.Unload(true);
        bundle=null;
    }
}
