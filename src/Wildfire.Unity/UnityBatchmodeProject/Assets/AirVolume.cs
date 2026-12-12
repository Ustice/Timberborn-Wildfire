using System;
using System.Collections.Generic;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public enum AirScene { Still, Crosswind, Shelf, Sealed, Channel, Vent }

    // One bounded experiment. Every buffer is local, including pressure scratch.
    public sealed class AirVolume : IDisposable
    {
        public const float StepSeconds = .025f;
        public readonly int Width, Height, Depth;
        public readonly float H;
        public int Count => Width * Height * Depth;
        public long Bytes { get; private set; }
        public int Tick { get; private set; }
        internal ComputeBuffer PreviousGas => nextGas;
        internal ComputeBuffer Velocity => velocity;
        internal ComputeBuffer Pressure => p;
        internal void ResumeAt(int tick) => Tick = tick;
        public ComputeBuffer Gas { get; private set; }
        public ComputeBuffer Walls { get; }
        internal ComputeBuffer Floors { get; }
        internal ReadOnlySpan<byte> Elevations => elevations;
        private readonly byte[] elevations;
        internal const int MaxElevation=9;
        public ComputeBuffer Budget { get; }
        private readonly ComputeShader shader;
        private readonly List<ComputeBuffer> buffers = new List<ComputeBuffer>();
        private readonly int init, predict, divergence, pressure, project, transport;
        private ComputeBuffer velocity, nextVelocity, nextGas, p, nextP, div;
        public float Wind { get; set; }
        internal float WindZ { get; set; }
        internal bool Directional { get; }

        // No interior solids or per-cell conservation ledger in this open stand.
        internal static AirVolume OpenGrove(ComputeShader source, int scale, bool directional=false) =>
            new AirVolume(source,scale,AirScene.Still,true,true,directional);

        internal GroveExtent Extent { get; }

        internal static AirVolume Terrain(ComputeShader source,GroveExtent extent,int[] heights,int datum)
        {
            if (extent==null) throw new ArgumentNullException(nameof(extent));
            if (extent.Columns%4!=0 || extent.Rows%4!=0)
                throw new ArgumentException("Exchange requires complete 4 by 4 tile groups.");
            if (heights==null || heights.Length!=extent.Count || Array.Exists(heights,h=>h<0 || h>MaxElevation))
                throw new ArgumentException("Expected a floor height per tile with space for canopy");
            return new AirVolume(source,GroveVolume.Scale,AirScene.Still,true,true,true,heights,datum,extent);
        }

        public AirVolume(ComputeShader source, int scale, AirScene scene, bool warmStart = true)
            : this(source,scale,scene,warmStart,false) {}

        private AirVolume(ComputeShader source, int scale, AirScene scene, bool warmStart, bool openGrove, bool directional=false, int[] heights=null, int datum=0, GroveExtent extent=null)
        {
            if (scale < 2 || scale > 4) throw new ArgumentOutOfRangeException(nameof(scale));
            Directional=directional;
            Extent = extent ?? GroveExtent.Standard;
            Width = checked(Extent.Columns*scale);
            if (datum<0 || datum>MaxElevation || (datum!=0 && scale!=4))
                throw new ArgumentOutOfRangeException(nameof(datum));
            Height = (12+datum)*scale;
            Depth = checked(Extent.Rows*scale);
            _ = checked(Width*Height*Depth);
            H = 1f/scale;
            Wind = scene == AirScene.Still || scene == AirScene.Sealed ? 0 : .85f;
            shader = UnityEngine.Object.Instantiate(source);
            try
            {
                if (openGrove)
                {
                    string keyword=heights!=null ? "RELIEF_GROVE" : directional ? "WIND_GROVE" : "OPEN_GROVE";
                    shader.EnableKeyword(keyword);
                    if (!shader.IsKeywordEnabled(keyword))
                        throw new NotSupportedException("Rebuild the field bundle for "+keyword);
                }
                init = Kernel("Initialize");
                predict = Kernel("Predict");
                divergence = Kernel("Divergence");
                pressure = Kernel("Pressure");
                project = Kernel("Project");
                transport = Kernel("Transport");
                shader.SetInts("Size", Width, Height, Depth);
                shader.SetFloat("H", H);
                shader.SetFloat("Dt", StepSeconds);
                shader.SetInt("Scene", (int)scene);
                shader.SetInt("WarmStart", warmStart ? 1 : 0);
                Gas = Buffer(8);
                nextGas = Buffer(8);
                velocity = Buffer(12);
                nextVelocity = Buffer(12);
                p = Buffer(4);
                nextP = Buffer(4);
                div = Buffer(4);
                if (heights!=null)
                {
                    elevations=Array.ConvertAll(heights,h=>(byte)h);
                    shader.SetInt("GroundDatum",datum*scale);
                    Floors=new ComputeBuffer(heights.Length,sizeof(uint));
                    buffers.Add(Floors);
                    Bytes+=heights.Length*sizeof(uint);
                    Floors.SetData(Array.ConvertAll(heights,h=>h*scale));
                    foreach (int k in new[] { predict, divergence, pressure, project, transport })
                        shader.SetBuffer(k,"Floors",Floors);
                    BindPressureFloors(scale);
                }
                if (!openGrove)
                {
                    Walls = Buffer(4);
                    Budget = Buffer(16);
                    foreach (int k in new[] { predict, divergence, pressure, project, transport })
                        shader.SetBuffer(k,"Walls",Walls);
                    shader.SetBuffer(init,"InitWalls",Walls);
                    shader.SetBuffer(init,"Budget",Budget);
                    shader.SetBuffer(transport,"Budget",Budget);
                }
                shader.SetBuffer(divergence,"DivOut",div);
                shader.SetBuffer(pressure,"Div",div);
                Reset();
            }
            catch { Dispose(); throw; }
        }

        private int Kernel(string name)
        {
            int k = shader.FindKernel(name);
            if (k < 0 || !shader.IsSupported(k)) throw new InvalidOperationException(name);
            return k;
        }

        private ComputeBuffer Buffer(int stride)
        {
            var b = new ComputeBuffer(Count,stride);
            buffers.Add(b);
            Bytes += (long)Count * stride;
            return b;
        }

        // Five 5-bit tile heights per horizontal air column. At this resolution
        // a sentinel of 31 clears even the highest possible roof (12+9).
        private void BindPressureFloors(int scale)
        {
            uint At(int x,int z) => x<0 || x>=Width || z<0 || z>=Depth
                ? 31u : elevations[x/scale+Extent.Columns*(z/scale)];
            var packed=new uint[Width*Depth];
            for (int z=0;z<Depth;z++)
            for (int x=0;x<Width;x++)
                packed[x+Width*z]=At(x,z) | At(x+1,z)<<5 | At(x-1,z)<<10 |
                    At(x,z+1)<<15 | At(x,z-1)<<20;
            var stencil=new ComputeBuffer(packed.Length,sizeof(uint));
            buffers.Add(stencil);
            Bytes+=packed.Length*sizeof(uint);
            stencil.SetData(packed);
            shader.SetBuffer(pressure,"PressureFloors",stencil);
        }

        private void Dispatch(int k) => shader.Dispatch(k, Width/8, Height/4, Depth/4);

        public void Reset()
        {
            Tick = 0;
            shader.SetBuffer(init,"AirOut",Gas);
            shader.SetBuffer(init,"VOut",velocity);
            Dispatch(init);
        }

        private void Move(int k)
        {
            shader.SetBuffer(k,"V",velocity);
            shader.SetBuffer(k,"VOut",nextVelocity);
            Dispatch(k);
            (velocity,nextVelocity) = (nextVelocity,velocity);
        }

        public void Step(int iterations, float emission = -1)
        {
            shader.SetInt("Frame",Tick);
            shader.SetFloat("Emission", emission);
            shader.SetFloat("Wind", Mathf.Clamp(Wind,Directional ? -1.6f : 0,1.6f));
            if (Directional) shader.SetFloat("WindZ", Mathf.Clamp(WindZ,-1.6f,1.6f));
            shader.SetBuffer(predict,"Air",Gas);
            Move(predict);
            if (iterations > 0) Project(iterations);
            shader.SetBuffer(transport,"V",velocity);
            shader.SetBuffer(transport,"Air",Gas);
            shader.SetBuffer(transport,"AirOut",nextGas);
            Dispatch(transport);
            (Gas,nextGas) = (nextGas,Gas);
            Tick++;
        }

        private void Project(int iterations)
        {
            shader.SetBuffer(divergence,"V",velocity);
            shader.SetBuffer(divergence,"POut",p);
            Dispatch(divergence);
            for (int i=0; i<iterations; i++)
            {
                shader.SetBuffer(pressure,"P",p);
                shader.SetBuffer(pressure,"POut",nextP);
                Dispatch(pressure);
                (p,nextP) = (nextP,p);
            }
            shader.SetBuffer(project,"P",p);
            Move(project);
        }

        public void Dispose()
        {
            foreach (var b in buffers) b.Dispose();
            buffers.Clear();
            if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
            else UnityEngine.Object.DestroyImmediate(shader);
        }
    }
}
