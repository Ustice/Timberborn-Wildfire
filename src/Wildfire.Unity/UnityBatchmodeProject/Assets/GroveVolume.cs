using System;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // The shipping experiment has one gameplay grid and one exchange clock.
    // Only the editor sensitivity study varies these. Presentation reads Gas.
    public sealed partial class GroveVolume : IDisposable
    {
        public const int Scale = 4, Interval = 4, Iterations = 24;
        private readonly int period, pressure, kernel;
        private readonly ComputeShader exchange;
        private readonly ComputeBuffer treeInput, uptake;
        private readonly Vector2[] state;
        private readonly float[] dose;
        public GroveExtent Extent => air.Extent;
        private readonly AirVolume air;
        public GroveFuel Fuel { get; }
        public ComputeBuffer Gas => air.Gas;
        public bool MatchesTerrain(ReadOnlySpan<int> heights,int datum)
        {
            if (air.Floors==null || air.Height/Scale-12!=datum || heights.Length!=Extent.Count) return false;
            for (int i=0;i<heights.Length;i++)
                if (heights[i]!=air.Elevations[i]) return false;
            return true;
        }
        public int Tick => air.Tick;
        private bool pending;
        public float Transfer(int index)
        {
            CollectTransfer();
            return dose[index];
        }

        public static GroveVolume WithWind(ComputeShader atmosphere, ComputeShader transfer) =>
            new GroveVolume(AirVolume.OpenGrove(atmosphere,Scale,true),transfer);

        public GroveVolume(ComputeShader atmosphere, ComputeShader transfer)
            : this(AirVolume.OpenGrove(atmosphere,Scale),transfer) {}

        // Test projection only. A zero-height entry locates the solver floor.
        // The caller separately retains the mask of columns with no solid ground.
        public static GroveVolume WithTerrain(ComputeShader atmosphere, ComputeShader transfer,int[] heights,int datum) =>
            WithTerrain(atmosphere,transfer,GroveExtent.Standard,heights,datum);

        public static GroveVolume WithTerrain(ComputeShader atmosphere,ComputeShader transfer,
            GroveExtent extent,int[] heights,int datum) =>
            new GroveVolume(AirVolume.Terrain(atmosphere,extent,heights,datum),transfer);

#if UNITY_EDITOR
        public ComputeBuffer VelocityField => air.Velocity;
        public long AirBufferBytes => air.Bytes;
        public static GroveVolume Reference(ComputeShader atmosphere, ComputeShader transfer) =>
            new GroveVolume(new AirVolume(atmosphere,Scale,AirScene.Still),transfer);

        public static GroveVolume Study(ComputeShader atmosphere, ComputeShader transfer,
            int scale, int interval, int iterations) => new GroveVolume(AirVolume.OpenGrove(atmosphere,scale),transfer,interval,iterations);
#endif

        private GroveVolume(AirVolume volume, ComputeShader transfer, int interval=Interval,
            int iterations=Iterations, (ComputeBuffer Buffer, int Offset) shared=default)
        {
            period = interval;
            pressure = iterations;
            air = volume;
            try
            {
                state = new Vector2[Extent.Count];
                dose = new float[Extent.Count];
                Fuel = air.Floors==null ? new GroveFuel() : new GroveFuel(Extent,air.Elevations);
                exchange = UnityEngine.Object.Instantiate(transfer);
                if (air.Floors!=null) exchange.EnableKeyword("RELIEF_GROVE");
                kernel = exchange.FindKernel("Exchange");
                if (kernel < 0 || !exchange.IsSupported(kernel)) throw new NotSupportedException("Canopy exchange");
                if (air.Floors!=null) exchange.SetBuffer(kernel,"Floors",air.Floors);
                treeInput = new ComputeBuffer(Extent.Count,8);
                if (shared.Buffer==null) uptake = new ComputeBuffer(Extent.Count,4);
                exchange.SetInt("Layers",air.Height);
                exchange.SetInt("Scale",air.Width/Extent.Columns);
                exchange.SetInt("Columns",Extent.Columns);
                exchange.SetInt("ExposureOffset",shared.Offset);
                exchange.SetFloat("Dt",AirVolume.StepSeconds);
                exchange.SetFloat("Absorption",CanopyHeat.Uptake);
                exchange.SetBuffer(kernel,"Exposure",shared.Buffer ?? uptake);
                exchange.SetBuffer(kernel,"Trees",treeInput);
            }
            catch { Dispose(); throw; }
        }

        public void Step(ReadOnlySpan<double> water, float wind, int ignition = -1) =>
            Step(water,new Vector2(wind,0),ignition);

        public void Step(ReadOnlySpan<double> water, Vector2 wind, int ignition = -1, ReadOnlySpan<RootSupply> moistRoots = default)
        {
            QueueStep(water,wind,ignition,moistRoots);
            CollectTransfer();
        }

        // Leave the exchange on the GPU while the host renders. The very
        // next step must collect it before it can update even one tree.
        public void QueueStep(ReadOnlySpan<double> water, Vector2 wind, int ignition = -1, ReadOnlySpan<RootSupply> moistRoots = default)
        {
            if (!air.Directional && (wind.y!=0 || wind.x<0))
                throw new InvalidOperationException("Use WithWind for signed wind vectors");
            if (!float.IsFinite(wind.x) || !float.IsFinite(wind.y))
                throw new ArgumentException("Nonfinite wind");
            CollectTransfer();
            air.WindZ=wind.y;
            Dispatch(water,wind.x,ignition,moistRoots);
            pending=Tick%period==0;
        }

        public void CollectTransfer()
        {
            if (!pending) return;
            // Integrate every step on GPU, then spend the full debit once
            // over the next period. The last packet remains in transit.
            uptake.GetData(dose);
            Distribute(dose);
            pending=false;
        }

        // Transfer belongs to the departing crown. Never carry an old
        // packet across a harvest or apply it to a future sapling.
        public void HarvestUnburned(int tile)
        {
            if (Tick==0 || Tick%period!=0)
                throw new InvalidOperationException("Harvest between completed exchanges.");
            CollectTransfer();
            Fuel.HarvestUnburned(tile);
            dose[tile]=0;
        }

        private void Dispatch(ReadOnlySpan<double> water, float wind, int ignition, ReadOnlySpan<RootSupply> moistRoots)
        {
            Fuel.Step(water,dose,ignition,moistRoots);
            for (int i=0; i<state.Length; i++)
            {
                var f=Fuel[i];
                state[i]=f==null ? new Vector2(0,-1) : new Vector2((float)f.Rate,(float)f.Heat);
            }
            air.Wind=wind;
            air.Step(pressure,0);
            treeInput.SetData(state);
            exchange.SetBuffer(kernel,"Gas",air.Gas);
            exchange.SetInt("First",(Tick-1)%period==0 ? 1 : 0);
            exchange.Dispatch(kernel,Extent.Columns/4,Extent.Rows/4,1);
            Fallout?.Step(air);
        }

        private void Distribute(ReadOnlySpan<float> packet)
        {
            for (int i=0; i<dose.Length; i++) dose[i]=packet[i]/period;
        }

        public void Dispose()
        {
            treeInput?.Dispose();
            uptake?.Dispose();
            Fallout?.Dispose();
            air.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(exchange);
            else UnityEngine.Object.DestroyImmediate(exchange);
        }
    }
}
