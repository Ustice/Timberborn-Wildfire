using System;
using System.Linq;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;

namespace Wildfire.Research;

internal sealed class GroveView : IDisposable
{
    private readonly GroveVolume grove;
    private readonly GroveDisplay display;
    private readonly ComputeBuffer history, rates;
    private readonly Vector2[] pairs;
    private readonly ComputeShader snapshot;
    private readonly Material material;
    private readonly GameObject host;
    private readonly Mesh mesh;
    private readonly GroveCards cards;
    private readonly int[] rises;
    private readonly Bounds bounds;
    private readonly int kernel;
    private float progress, previous, current;

    public GroveView(AssetBundle bundle,GroveVolume grove,GroveSite site)
    {
        this.grove=grove;
        var center=site.Center;
        var size=grove.Extent;
        pairs=new Vector2[size.Count];
        try
        {
            display=new GroveDisplay(bundle.LoadAsset<ComputeShader>("GroveDisplay"),2,size);
            snapshot=bundle.LoadAsset<ComputeShader>("FieldHistory");
            kernel=snapshot.FindKernel("Snapshot");
            history=new ComputeBuffer(display.Field.count,8);
            rates=new ComputeBuffer(size.Count,8);
            snapshot.SetBuffer(kernel,"Gas",display.Field);
            snapshot.SetBuffer(kernel,"History",history);
            bool compact=SystemInfo.supportsIndirectArgumentsBuffer && bundle.Contains("assets/fieldcards.shader");
            material=new Material(bundle.LoadAsset<Shader>(compact ? "FieldCards" : "Field"));
            material.SetBuffer("History",history);
            material.SetBuffer("TreeRates",rates);
            material.SetInt("Grove",1);
            material.SetInt("Columns",size.Columns);
            material.SetInt("SmokeCount",history.count);
            material.SetVector("Origin",center-new Vector3(size.Columns/2,2,size.Rows/2));
            material.SetFloat("Wind",.85f);
            var tiles=Enumerable.Range(0,size.Count).Where(i=>grove.Fuel[i]!=null).ToArray();
            if (compact)
            {
                bounds=new Bounds(center,Vector3.one*Math.Max(32,size.Columns+16));
                rises=new int[size.Count];
                foreach (int tile in tiles) rises[tile]=site.Position(tile).z-site.Datum;
                cards=new GroveCards(bundle.LoadAsset<ComputeShader>("FieldCull"),history,size.Count,material);
                Debug.Log($"GROVE cards {cards.BufferBytes} bytes for {tiles.Length} trees");
            }
            else
            {
                // Older local bundles only contain the original vertex shader.
                mesh=FieldProbe.Billboards(display.Field.count,center,tiles,site);
                Debug.Log($"GROVE mesh {mesh.vertexCount} vertices for {tiles.Length} trees");
                host=new GameObject("Wildfire grove preview");
                host.AddComponent<MeshFilter>().sharedMesh=mesh;
                host.AddComponent<MeshRenderer>().sharedMaterial=material;
            }
            Capture(1);
        }
        catch { Dispose(); throw; }
    }

    public void SetWind(Vector2 wind)
    {
        material.SetFloat("Wind",wind.x);
        material.SetFloat("WindZ",wind.y);
    }

    public void Capture(int pace)
    {
        display.Refresh(grove);
        snapshot.SetInt("First",grove.Tick==0?1:0);
        snapshot.Dispatch(kernel,history.count/128,1,1);
        for(int i=0;i<pairs.Length;i++)
            pairs[i]=new Vector2(pairs[i].y,(float)(grove.Fuel[i]?.Rate??0));
        rates.SetData(pairs);
        cards?.Update(pairs,rises);
        previous=current;
        // Keep particle motion on game time while the plume follows the solver.
        current=grove.Tick*AirVolume.StepSeconds*pace;
        progress=0;
    }

    public void Present(float speed,float interval)
    {
        progress=speed==0 ? 1 : Mathf.Min(1,progress+Time.unscaledDeltaTime*speed/interval);
        material.SetFloat("Progress",progress);
        material.SetFloat("Clock",Mathf.Lerp(previous,current,progress));
        if (cards!=null)
            Graphics.DrawProceduralIndirect(material,bounds,MeshTopology.Triangles,cards.Args);
    }

    public void Dispose()
    {
        if(host)
        {
            host.SetActive(false);
            UnityEngine.Object.Destroy(host);
        }
        if(mesh) UnityEngine.Object.Destroy(mesh);
        if(material) UnityEngine.Object.Destroy(material);
        cards?.Dispose();
        rates?.Dispose();
        history?.Dispose();
        display?.Dispose();
    }
}
