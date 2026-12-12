using System;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public sealed partial class GroveVolume
    {
        public GroveFallout Fallout { get; private set; }

        public GroveFallout TrackFallout(ComputeShader source,float[] fractions)
        {
            if (!Directional || Tick!=0 || Fallout!=null || air.Width!=Scale*GroveFuel.Width)
                throw new InvalidOperationException("Expected a fresh directional grove");
            return Fallout=new GroveFallout(source,air,treeInput,fractions);
        }
    }

    // The grove owns this optional tracer. Stepping it requires no CPU readback.
    public sealed class GroveFallout : IDisposable
    {
        private readonly ComputeShader shader;
        private readonly int kernel,count;
        private readonly ComputeBuffer sources,unused;
        internal ReadOnlySpan<float> Fractions => fractions;
        private readonly float[] fractions;
        private ComputeBuffer tracer,next;
        public ComputeBuffer Columns { get; }
        public bool TracksTags => tracer!=null;
        public int AirCellCount => count;

        internal GroveFallout(ComputeShader source,AirVolume air,ComputeBuffer trees,float[] fractions)
        {
            if (fractions.Length!=GroveFuel.Count || Array.Exists(fractions,x=>!(x>=0 && x<=1)))
                throw new ArgumentException("Expected a fraction per tile");
            this.fractions=(float[])fractions.Clone();
            shader=UnityEngine.Object.Instantiate(source);
            try
            {
                count=air.Count;
                if (air.Floors!=null) shader.EnableKeyword("RELIEF_GROVE");
                kernel=shader.FindKernel("Settle");
                if (!shader.IsSupported(kernel))
                    throw new NotSupportedException("Settle");
                if (air.Floors!=null) shader.SetBuffer(kernel,"Floors",air.Floors);
                if (Array.Exists(fractions,v=>v>0)) BeginTracking();
                sources=new ComputeBuffer(GroveFuel.Count,4);
                sources.SetData(this.fractions);
                Columns=new ComputeBuffer(air.Width*air.Depth,16);
                shader.SetInts("Size",air.Width,air.Height,air.Depth);
                shader.SetInt("Scale",GroveVolume.Scale);
                shader.SetFloat("H",air.H);
                shader.SetFloat("Dt",AirVolume.StepSeconds);
                shader.SetBuffer(kernel,"SourceFraction",sources);
                shader.SetBuffer(kernel,"Trees",trees);
                shader.SetBuffer(kernel,"Fallout",Columns);
                // Metal requires bound buffers even when the uniform skips transport.
                unused=new ComputeBuffer(1,4);
            }
            catch { Dispose(); throw; }
        }

        // A source can turn clean while tagged smoke is still in flight.
        // Once activated the two buffers live as long as the air volume.
        private void BeginTracking(float[] saved=null)
        {
            tracer=new ComputeBuffer(count,4);
            next=new ComputeBuffer(count,4);
            tracer.SetData(saved ?? new float[count]);
        }

        public void ReadTags(float[] data)
        {
            if (data.Length!=count) throw new ArgumentException("Wrong tag volume");
            if (TracksTags) tracer.GetData(data);
            else Array.Clear(data,0,data.Length);
        }

        internal void RestoreTags(float[] data)
        {
            if (TracksTags) tracer.SetData(data);
            else if (Array.Exists(data,v=>v!=0)) BeginTracking(data);
        }

        public static (double Total,double Tagged) Deposit(ReadOnlySpan<Vector4> columns,int tile)
        {
            const int n=GroveVolume.Scale;
            int x=tile%GroveFuel.Width, y=tile/GroveFuel.Width;
            double mass=0,part=0;
            for (int j=0;j<n;j++)
            for (int i=0;i<n;i++)
            {
                var column=columns[x*n+i+GroveFuel.Width*n*(y*n+j)];
                mass+=column.x;
                part+=column.y;
            }
            return (mass,part);
        }

        // Only newly emitted smoke takes the current source composition.
        // The old cloud and the ground retain their mixture.
        public void UpdateSources(float[] values)
        {
            if (values.Length!=fractions.Length || Array.Exists(values,x=>!(x>=0 && x<=1)))
                throw new ArgumentException("Expected a fraction per tile");
            if (values.AsSpan().SequenceEqual(fractions)) return;
            if (!TracksTags) BeginTracking();
            values.CopyTo(fractions,0);
            sources.SetData(fractions);
        }

        internal void Step(AirVolume air)
        {
            shader.SetInt("Tracking",TracksTags ? 1 : 0);
            shader.SetInt("First",air.Tick==1 ? 1 : 0);
            shader.SetFloat("Wind",Mathf.Clamp(air.Wind,-1.6f,1.6f));
            shader.SetFloat("WindZ",Mathf.Clamp(air.WindZ,-1.6f,1.6f));
            shader.SetBuffer(kernel,"PreviousGas",air.PreviousGas);
            shader.SetBuffer(kernel,"Gas",air.Gas);
            shader.SetBuffer(kernel,"Velocity",air.Velocity);
            shader.SetBuffer(kernel,"Tagged",tracer ?? sources);
            shader.SetBuffer(kernel,"NextTagged",next ?? unused);
            shader.Dispatch(kernel,air.Width/8,air.Depth/8,1);
            (tracer,next)=(next,tracer);
        }

        public void Dispose()
        {
            tracer?.Dispose();
            next?.Dispose();
            sources?.Dispose();
            unused?.Dispose();
            Columns?.Dispose();
            if (!shader) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
            else UnityEngine.Object.DestroyImmediate(shader);
        }
    }
}
