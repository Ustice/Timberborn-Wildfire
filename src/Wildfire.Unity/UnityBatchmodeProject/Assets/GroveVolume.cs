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
        private readonly Vector2[] state = new Vector2[GroveFuel.Count];
        private readonly float[] dose = new float[GroveFuel.Count];
        private readonly AirVolume air;
        public GroveFuel Fuel { get; } = new GroveFuel();
        public ComputeBuffer Gas => air.Gas;
        public int Tick => air.Tick;
        public float Transfer(int index) => dose[index];

        public GroveVolume(ComputeShader atmosphere, ComputeShader transfer)
            : this(atmosphere,transfer,Scale,Interval,Iterations) {}

#if UNITY_EDITOR
        public long AirBufferBytes => air.Bytes;
        public static GroveVolume Reference(ComputeShader atmosphere, ComputeShader transfer) =>
            new GroveVolume(atmosphere,transfer,Scale,Interval,Iterations,true);

        public static GroveVolume Study(ComputeShader atmosphere, ComputeShader transfer,
            int scale, int interval, int iterations) => new GroveVolume(atmosphere,transfer,scale,interval,iterations);
#endif

        private GroveVolume(ComputeShader atmosphere, ComputeShader transfer, int scale, int interval, int iterations, bool reference = false)
        {
            period = interval;
            pressure = iterations;
            air = reference ? new AirVolume(atmosphere,scale,AirScene.Still) : AirVolume.OpenGrove(atmosphere,scale);
            try
            {
                exchange = UnityEngine.Object.Instantiate(transfer);
                kernel = exchange.FindKernel("Exchange");
                if (kernel < 0 || !exchange.IsSupported(kernel)) throw new NotSupportedException("Canopy exchange");
                treeInput = new ComputeBuffer(GroveFuel.Count,8);
                uptake = new ComputeBuffer(GroveFuel.Count,4);
                exchange.SetInt("Scale",scale);
                exchange.SetFloat("Dt",AirVolume.StepSeconds);
                exchange.SetFloat("Absorption",CanopyHeat.Uptake);
                exchange.SetBuffer(kernel,"Exposure",uptake);
                exchange.SetBuffer(kernel,"Trees",treeInput);
            }
            catch { Dispose(); throw; }
        }

        public void Step(ReadOnlySpan<double> water, float wind, int ignition = -1)
        {
            Fuel.Step(water,dose,ignition);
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
            exchange.Dispatch(kernel,GroveFuel.Width/4,GroveFuel.Depth/4,1);
            if (Tick%period != 0) return;
            // Integrate every step on GPU, then spend the full debit once
            // over the next period. The last packet remains in transit.
            uptake.GetData(dose);
            for (int i=0; i<dose.Length; i++) dose[i]/=period;
        }

        public void Dispose()
        {
            treeInput?.Dispose();
            uptake?.Dispose();
            air.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(exchange);
            else UnityEngine.Object.DestroyImmediate(exchange);
        }
    }
}
