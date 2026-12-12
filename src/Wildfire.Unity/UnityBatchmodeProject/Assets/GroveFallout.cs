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
        private readonly int kernel;
        private readonly ComputeBuffer sources;
        internal ReadOnlySpan<float> Fractions => fractions;
        private readonly float[] fractions;
        private ComputeBuffer tracer,next;
        public ComputeBuffer Columns { get; }
        public ComputeBuffer Airborne => tracer;

        internal GroveFallout(ComputeShader source,AirVolume air,ComputeBuffer trees,float[] fractions)
        {
            if (fractions.Length!=GroveFuel.Count || Array.Exists(fractions,x=>!(x>=0 && x<=1)))
                throw new ArgumentException("Expected a fraction per tile");
            this.fractions=(float[])fractions.Clone();
            shader=UnityEngine.Object.Instantiate(source);
            try
            {
                kernel=shader.FindKernel("Settle");
                if (!shader.IsSupported(kernel)) throw new NotSupportedException("Settle");
                tracer=new ComputeBuffer(air.Count,4);
                tracer.SetData(new float[air.Count]);
                next=new ComputeBuffer(air.Count,4);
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
            }
            catch { Dispose(); throw; }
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
            values.CopyTo(fractions,0);
            sources.SetData(fractions);
        }

        internal void Step(AirVolume air)
        {
            shader.SetInt("First",air.Tick==1 ? 1 : 0);
            shader.SetFloat("Wind",Mathf.Clamp(air.Wind,-1.6f,1.6f));
            shader.SetFloat("WindZ",Mathf.Clamp(air.WindZ,-1.6f,1.6f));
            shader.SetBuffer(kernel,"PreviousGas",air.PreviousGas);
            shader.SetBuffer(kernel,"Gas",air.Gas);
            shader.SetBuffer(kernel,"Velocity",air.Velocity);
            shader.SetBuffer(kernel,"Tagged",tracer);
            shader.SetBuffer(kernel,"NextTagged",next);
            shader.Dispatch(kernel,air.Width/8,air.Depth/8,1);
            (tracer,next)=(next,tracer);
        }

        public void Dispose()
        {
            tracer?.Dispose();
            next?.Dispose();
            sources?.Dispose();
            Columns?.Dispose();
            if (!shader) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
            else UnityEngine.Object.DestroyImmediate(shader);
        }
    }
}
