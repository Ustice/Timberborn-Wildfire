using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    internal enum WaterTrial { Dry, Overhead, Shallow, Immersion }

    internal sealed class TreeTrial : IDisposable
    {
        public readonly PlumeView View;
        public readonly TreeFuel Fuel = new TreeFuel();
        public readonly ComputeBuffer Ash;
        public AirVolume Air => View.Volume;
        public float Depth { get; private set; }
        private readonly WaterTrial water;
        private readonly ChannelReplay.Frame[] samples;
        public float Contact { get; private set; }
        private readonly ComputeShader fallout;
        private readonly int deposit;

        public TreeTrial(WaterTrial water)
        {
            this.water = water;
            var file = Path.Combine(Application.dataPath, "../../../../docs/research/channel.trace");
            samples = new ChannelReplay(File.ReadLines(file)).Frames;
            View = new PlumeView(AirScene.Still, 4);
            try
            {
                fallout = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Fallout.compute"));
                deposit = fallout.FindKernel("Deposit");
                Ash = new ComputeBuffer(Air.Width * Air.Depth, sizeof(float));
                fallout.SetInts("Size", Air.Width, Air.Height, Air.Depth);
                fallout.SetFloat("H", Air.H);
                fallout.SetFloat("Dt", AirVolume.StepSeconds);
                fallout.SetBuffer(deposit,"Ash",Ash);
            }
            catch { Dispose(); throw; }
        }

        // Hold samples from channel.trace for inspection. The first interval
        // is the tree base at z=4. Water in the z=6 interval cannot reach it.
        public void Step()
        {
            int t = Air.Tick;
            int sample = water == WaterTrial.Dry || t < 120 || t >= 480 ? 1 :
                water == WaterTrial.Overhead || t < 240 ? 11 :
                water == WaterTrial.Shallow || t < 360 ? 21 : 31;
            var frame = samples[sample - 1];
            Contact = Math.Max(frame.Low.Contact(4), frame.High.Contact(4));
            Depth = frame.Low.Depth;
            Fuel.Step(Contact, t == 40 ? 1 : 0);
            Air.Wind = t < 160 ? .06f : 1.18f;
            Air.Step(24,(float)Fuel.Rate);
            fallout.SetInt("First", t == 0 ? 1 : 0);
            fallout.SetBuffer(deposit,"Gas",Air.Gas);
            fallout.Dispatch(deposit,Air.Width/8,Air.Depth/8,1);
        }

        public void Dispose()
        {
            Ash?.Dispose();
            UnityEngine.Object.DestroyImmediate(fallout);
            View.Dispose();
        }
    }
}
