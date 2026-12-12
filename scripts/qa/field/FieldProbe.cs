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
        if (air.Tick >= 720)
        {
            speed.ChangeSpeed(0);
            if (++ending == 5) Capture("end");
            if (ending >= 50) Finish();
        }
        else if (air.Tick >= 240 && hold < 100)
        {
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            hold++;
            if (hold == 10) Capture("close");
            if (hold == 35) camera.RestoreState(new CameraState(new Vector3(38,7,29),1.1f,35,50));
            if (hold == 80) Capture("settlement");
            if (hold == 100) speed.ChangeSpeed(3);
        }
    }

    private void Initialize()
    {
        bundle = AssetBundle.LoadFromFile(Path.Combine(path,"field"));
        air = new AirVolume(bundle.LoadAsset<ComputeShader>("Atmosphere"),2,AirScene.Still);
        material = new Material(bundle.LoadAsset<Shader>("Field"));
        if (!material.shader.isSupported) throw new NotSupportedException("Field shader");
        material.SetVector("Origin",Pine);
        material.SetBuffer("Gas",air.Gas);
        display = new GameObject("Wildfire field probe");
        mesh = Billboards(air.Count+200);
        display.AddComponent<MeshFilter>().sharedMesh = mesh;
        display.AddComponent<MeshRenderer>().sharedMaterial = material;
        camera.RestoreState(new CameraState(Pine+Vector3.up*1.5f,-3.8f,35,34));
        speed.ChangeSpeed(1);
        active = true;
        Debug.Log("FIELD ready");
    }

    private static Mesh Billboards(int count)
    {
        var points = new Vector3[4*count];
        var uv = new Vector2[4*count];
        var indices = new int[6*count];
        for (int i=0;i<count;i++)
        {
            int b=i*4;
            for(int j=0;j<4;j++) points[b+j]=new Vector3(i,0,0);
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
        return new Mesh { vertices=points, uv=uv, triangles=indices, bounds=new Bounds(Pine,Vector3.one*32) };
    }

    public void Tick()
    {
        if (!active || air.Tick >= 720) return;
        var watch=Stopwatch.StartNew();
        elapsed+=clock.TickIntervalInSeconds;
        while (elapsed+1e-8 >= TreeFuel.StepSeconds && air.Tick<720)
        {
            int t=air.Tick;
            fuel.Step(t<240 || t>=480 ? 0 : t<360 ? .2463977 : 1.29252827,t==40?1:0);
            air.Wind=t<160?.06f:1.18f;
            air.Step(24,(float)fuel.Rate);
            elapsed-=TreeFuel.StepSeconds;
        }
        air.Gas.GetData(fence,0,0,1);
        watch.Stop();
        material.SetBuffer("Gas",air.Gas);
        material.SetFloat("Burn",(float)fuel.Rate);
        material.SetFloat("Clock",air.Tick*AirVolume.StepSeconds);
        material.SetFloat("Wind",air.Wind);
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
        air?.Dispose();
        if(bundle) bundle.Unload(true);
    }
}
