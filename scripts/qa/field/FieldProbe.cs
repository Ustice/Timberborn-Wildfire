using System;
using System.IO;
using Bindito.Core;
using Timberborn.CameraSystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Research;

[Context("Game")]
public sealed class FieldConfiguration : Configurator
{
    protected override void Configure() => Bind<FieldProbe>().AsSingleton();
}

// Development only. Save-specific coordinates, temporary camera and speed control.
// The tree never writes damage, water or resources into the game.
public sealed class FieldProbe(GameLoader loader, SpeedManager speed, CameraService camera,
    ITickService clock) : ITickableSingleton, IUpdatableSingleton, IDisposable
{
    private static readonly Vector3 Pine = new(41.5f,8,29.5f);
    private readonly TreeFuel fuel = new();
    private readonly Vector2[] fence = new Vector2[1];
    private readonly string path = Environment.GetEnvironmentVariable("FIELD_DIR");
    private AirVolume air;
    private AssetBundle bundle;
    private Material material;
    private GameObject display;
    private Mesh mesh;
    private ComputeShader snapshot;
    private ComputeBuffer history;
    private int kernel;
    private bool record;
    private float nextCapture;
    private int sequence;
    private float lastRate, lastWind, lastTime, progress;
    private int frame, hold, ending;
    private double elapsed;
    private bool active, finished, released;

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName != "QA-Field90-Disposable") return;
        if (frame == 0 && string.IsNullOrEmpty(path)) { finished=true; return; }
        if (++frame < 60) { speed.ChangeSpeed(0); return; }
        if (frame == 60)
        {
            try { Initialize(); }
            catch (Exception e) { Debug.LogException(e); Finish(); }
            return;
        }
        Present();
        if (record && Time.unscaledTime >= nextCapture)
        {
            Capture($"frame-{sequence++:D4}");
            Debug.Log($"FIELD capture {sequence} {Time.unscaledTime:R} {air.Tick} {progress:R}");
            nextCapture=Time.unscaledTime+.075f;
        }
        if (air.Tick >= 720)
        {
            speed.ChangeSpeed(0);
            if (++ending == 5 && !record) Capture("end");
            if (ending >= 50) Finish();
        }
        else if (air.Tick >= 240 && hold < 100)
        {
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            hold++;
            if (hold == 10 && !record) Capture("close");
            if (hold == 35) camera.RestoreState(new CameraState(new Vector3(38,7,29),1.1f,35,50));
            if (hold == 80 && !record) Capture("settlement");
            if (hold == 100) speed.ChangeSpeed(3);
        }
    }

    private void Initialize()
    {
        record = File.Exists(Path.Combine(path,"record"));
        bundle = AssetBundle.LoadFromFile(Path.Combine(path,"field"));
        air = new AirVolume(bundle.LoadAsset<ComputeShader>("Atmosphere"),2,AirScene.Still);
        material = new Material(bundle.LoadAsset<Shader>("Field"));
        if (!material.shader.isSupported) throw new NotSupportedException("Field shader");
        material.SetVector("Origin",Pine);
        snapshot = bundle.LoadAsset<ComputeShader>("FieldHistory");
        kernel = snapshot.FindKernel("Snapshot");
        history = new ComputeBuffer(air.Count,8);
        snapshot.SetBuffer(kernel,"History",history);
        Snapshot();
        material.SetBuffer("History",history);
        material.SetBuffer("TreeRates",history);
        display = new GameObject("Wildfire field probe");
        mesh = Billboards(air.Count,Pine,new[]{0});
        display.AddComponent<MeshFilter>().sharedMesh = mesh;
        display.AddComponent<MeshRenderer>().sharedMaterial = material;
        camera.RestoreState(new CameraState(Pine+Vector3.up*1.5f,-3.8f,35,34));
        speed.ChangeSpeed(1);
        active = true;
        Debug.Log("FIELD ready");
    }

    internal static Mesh Billboards(int smoke, Vector3 center, int[] tiles, GroveSite site=null)
    {
        const int particles=200;
        int count=smoke+particles*tiles.Length;
        var points = new Vector3[4*count];
        var uv = new Vector2[4*count];
        var indices = new int[6*count];
        for (int i=0;i<count;i++)
        {
            int b=i*4;
            // Preserve shader indices and random seeds across holes in the stand.
            int flame=i-smoke;
            int tile=i<smoke ? -1 : tiles[flame/particles];
            int id=tile<0 ? i : smoke+tile*particles+flame%particles;
            // The display volume starts at the original stand elevation.
            int rise=tile<0 || site==null ? 0 : site.Position(tile).z-site.Datum;
            for(int j=0;j<4;j++) points[b+j]=new Vector3(id,rise,0);
            uv[b]=new Vector2(-1,-1);
            uv[b+1]=new Vector2(1,-1);
            uv[b+2]=new Vector2(1,1);
            uv[b+3]=new Vector2(-1,1);
            int k=i*6;
            indices[k]=indices[k+3]=b;
            indices[k+1]=b+1;
            indices[k+2]=indices[k+4]=b+2;
            indices[k+5]=b+3;
        }
        return new Mesh {
            indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,
            vertices=points, uv=uv, triangles=indices, bounds=new Bounds(center,Vector3.one*Math.Max(32,(site?.Extent.Columns ?? 0)+16))
        };
    }

    private void Snapshot()
    {
        snapshot.SetBuffer(kernel,"Gas",air.Gas);
        snapshot.SetInt("First",air.Tick==0 ? 1 : 0);
        snapshot.Dispatch(kernel,air.Count/128,1,1);
    }

    // Visual interpolation only. The next fuel update never samples the display.
    private void Present()
    {
        progress = speed.CurrentSpeed == 0 ? 1 :
            Mathf.Min(1,progress+Time.unscaledDeltaTime*speed.CurrentSpeed/clock.TickIntervalInSeconds);
        material.SetFloat("Progress",progress);
        material.SetFloat("Burn",Mathf.Lerp(lastRate,(float)fuel.Rate,progress));
        material.SetFloat("Clock",Mathf.Lerp(lastTime,air.Tick*AirVolume.StepSeconds,progress));
        material.SetFloat("Wind",Mathf.Lerp(lastWind,air.Wind,progress));
    }

    public void Tick()
    {
        if (!active || air.Tick >= 720) return;
        var watch=Stopwatch.StartNew();
        lastRate=(float)fuel.Rate;
        lastTime=air.Tick*AirVolume.StepSeconds;
        lastWind=air.Wind;
        elapsed+=clock.TickIntervalInSeconds;
        while (elapsed+1e-8 >= TreeFuel.StepSeconds && air.Tick<720)
        {
            int t=air.Tick;
            fuel.Step(t<240 || t>=480 ? 0 : t<360 ? .2463977 : 1.29252827,t==40?1:0);
            air.Wind=t<160?.06f:1.18f;
            air.Step(24,(float)fuel.Rate);
            elapsed-=TreeFuel.StepSeconds;
        }
        Snapshot();
        progress=0;
        history.GetData(fence,0,0,1);
        watch.Stop();
        Debug.Log(FormattableString.Invariant($"FIELD tick {air.Tick} {speed.CurrentSpeed} {watch.Elapsed.TotalMilliseconds:F3} {fuel.Remaining:F6}"));
    }

    private void Capture(string name) =>
        ScreenCapture.CaptureScreenshot(Path.Combine(path,name+".png"));

    private void Finish()
    {
        active=false;
        finished=true;
        speed.ChangeSpeed(0);
        Dispose();
        Debug.Log("FIELD done");
    }

    public void Dispose()
    {
        active=false;
        if (released) return;
        released=true;
        if(display)
        {
            display.SetActive(false);
            UnityEngine.Object.Destroy(display);
        }
        if(material) UnityEngine.Object.Destroy(material);
        if(mesh) UnityEngine.Object.Destroy(mesh);
        history?.Dispose();
        air?.Dispose();
        if(bundle) bundle.Unload(true);
    }
}
