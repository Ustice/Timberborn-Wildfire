using System;
using System.IO;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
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
    ITickableSingletonService phase) : ITickableSingleton, IUpdatableSingleton, IDisposable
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
                }
                camera.RestoreState(new CameraState(new Vector3(24,5,3),-1.75f,0,58));
                Start();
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
        grove=new GroveVolume(bundle.LoadAsset<ComputeShader>("Atmosphere"),bundle.LoadAsset<ComputeShader>("Grove"));
        int count=0;
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview || entity.GetComponent<TemplateSpec>().TemplateName!="Pine") continue;
            var c=block.Coordinates;
            if (c.x<17 || c.x>30 || c.y<1 || c.y>6 || c.z!=4) continue;
            grove.Fuel.Plant(c.x-16,c.y);
            count++;
        }
        if (count!=47 || grove.Fuel[67]==null) throw new InvalidDataException($"Expected 47 pines with ignition tile. Found {count}.");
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
        double spent=0,far=0;
        int burning=0;
        for(int i=0;i<GroveFuel.Count;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null) continue;
            if(tree.Rate>0) burning++;
            spent+=TreeFuel.Capacity-tree.Remaining;
            if(i%16>7) far+=TreeFuel.Capacity-tree.Remaining;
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
