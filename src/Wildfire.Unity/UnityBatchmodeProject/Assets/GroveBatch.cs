using System;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public sealed partial class GroveVolume
    {
        // Independent patches with one exchange clock. No flow between patches.
        // Expose only fuel and snapshots so a caller cannot step one patch twice.
        public sealed class Batch : IDisposable
        {
            public readonly struct Input
            {
                internal readonly double[] Water;
                internal readonly float Wind;
                internal readonly int Ignition;
                public Input(double[] water, float wind, int ignition=-1)
                {
                    Water=water;
                    Wind=wind;
                    Ignition=ignition;
                }
            }

            private readonly GroveVolume[] patches;
            private readonly ComputeBuffer exposure;
            private readonly float[] packet;

            public Batch(ComputeShader atmosphere, ComputeShader transfer, int count)
            {
                if (count<1) throw new ArgumentOutOfRangeException(nameof(count));
                packet=new float[checked(count*GroveFuel.Count)];
                patches=new GroveVolume[count];
                exposure=new ComputeBuffer(packet.Length,sizeof(float));
                try
                {
                    for (int i=0;i<count;i++)
                    {
                        patches[i]=new GroveVolume(AirVolume.OpenGrove(atmosphere,Scale),transfer,
                            shared:(exposure,i*GroveFuel.Count));
                    }
                }
                catch { Dispose(); throw; }
            }

            public GroveFuel Fuel(int index) => patches[index].Fuel;
            public byte[] Capture(int index) => patches[index].Capture();

            public void Step(ReadOnlySpan<Input> inputs)
            {
                if (inputs.Length!=patches.Length) throw new ArgumentException("One input per grove required");
                // Validate the entire group before advancing the first patch.
                foreach (var input in inputs)
                {
                    if (input.Water?.Length!=GroveFuel.Count || !float.IsFinite(input.Wind))
                        throw new ArgumentException("Missing grove water or invalid wind");
                    foreach (double depth in input.Water)
                        if (!(depth>=0 && double.IsFinite(depth))) throw new ArgumentException("Invalid depth");
                }
                for (int i=0;i<patches.Length;i++)
                    patches[i].Dispatch(inputs[i].Water,inputs[i].Wind,inputs[i].Ignition,default);
                if (patches[0].Tick%Interval!=0) return;
                exposure.GetData(packet);
                for (int i=0;i<patches.Length;i++)
                    patches[i].Distribute(packet.AsSpan(i*GroveFuel.Count,GroveFuel.Count));
            }

            public void Dispose()
            {
                foreach (var patch in patches) patch?.Dispose();
                exposure.Dispose();
            }
        }
    }
}
