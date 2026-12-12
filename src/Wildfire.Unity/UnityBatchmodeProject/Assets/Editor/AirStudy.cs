using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using System.Diagnostics;
using Debug = UnityEngine.Debug;

namespace Wildfire.Playground
{
    public static class AirStudy
    {
        public static void Run()
        {
            var path = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var brief = Environment.GetEnvironmentVariable("AIR_BRIEF") == "1";
            Debug.Log($"AIR device {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
            using var table = new StreamWriter(Path.Combine(path,"metrics.csv"));
            table.AutoFlush = true;
            table.WriteLine("scene,scale,iterations,tick,bytes,msPerTick,emitted,retained,escaped,massError,above,centroidX,centroidY,maxDensity,rmsDivergence");
            foreach (int scale in brief ? new[] { 2 } : new[] { 2,4 })
            foreach (AirScene scene in Enum.GetValues(typeof(AirScene)))
            foreach (int iterations in new[] { 0, 24 })
            {
                using var volume = new AirVolume(shader,scale,scene);
                var data = new Vector2[volume.Count];
                var ledger = new Vector4[volume.Count];
                var walls = new uint[volume.Count];
                volume.Walls.GetData(walls);
                for (int i=0;i<5;i++) volume.Step(iterations);
                volume.Reset();
                var clock = new Stopwatch();
                var fence = new Vector2[1];
                volume.Gas.GetData(fence,0,0,1);
                using var file = new BinaryWriter(File.Create(Path.Combine(path,$"{scene}-{scale}-{iterations}.bin")));
                for (int j=0;j<(brief?40:100);j++)
                {
                    clock.Start();
                    for(int t=0;t<4;t++) volume.Step(iterations);
                    volume.Gas.GetData(fence,0,0,1);
                    clock.Stop();
                    volume.Gas.GetData(data);
                    var raw = new byte[volume.Count*8];
                    Buffer.BlockCopy(ToFloats(data),0,raw,0,raw.Length);
                    file.Write(raw);
                    if (volume.Tick % 80 != 0) continue;
                    volume.Budget.GetData(ledger);
                    Report(volume,scene,iterations,table,clock.Elapsed.TotalMilliseconds/80,data,ledger,walls);
                    clock.Reset();
                }
            }
        }

        private static float[] ToFloats(Vector2[] pairs)
        {
            var values = new float[2*pairs.Length];
            for (int i=0;i<pairs.Length;i++) { values[i*2]=pairs[i].x; values[2*i+1]=pairs[i].y; }
            return values;
        }

        private static void Report(AirVolume v, AirScene scene, int it, StreamWriter table, double ms,
            Vector2[] data, Vector4[] ledger, uint[] walls)
        {
            double emitted=0, retained=0, escaped=0, above=0, x=0, y=0, peak=0, div=0;
            int fluid=0;
            double dv=v.H*v.H*v.H;
            for (int i=0;i<data.Length;i++)
            {
                float q=data[i].x;
                if (!(q>=0 && q<float.PositiveInfinity) || (walls[i]!=0 && q!=0) || ledger[i].w!=0)
                    throw new InvalidDataException($"Invalid density or wall flux at {i} in {scene}");
                double h=(i/v.Width%v.Height+.5)*v.H;
                emitted+=ledger[i].x*dv;
                escaped+=ledger[i].y*dv;
                retained+=q*dv;
                if (h>=5.5) above+=q*dv;
                x+=q*dv*(i%v.Width+.5)*v.H;
                y+=q*dv*h;
                peak=Math.Max(peak,q);
                div+=ledger[i].z;
                if(walls[i]==0) fluid++;
            }
            double error=(retained+escaped-emitted)/emitted;
            if (Math.Abs(error)>1e-4 || emitted<=0 || (scene==AirScene.Sealed && above>0))
                throw new InvalidDataException($"Budget failed {scene} {v.Tick} {emitted} {retained} {escaped} {above}");
            var row=FormattableString.Invariant($"{scene},{1/v.H},{it},{v.Tick},{v.Bytes},{ms:F4},{emitted:F6},{retained:F6},{escaped:F6},{error:E4},{above:F6},{x/retained:F3},{y/retained:F3},{peak:F4},{Math.Sqrt(div/((double)fluid*v.Tick)):F5}");
            table.WriteLine(row);
            Debug.Log("AIR "+row);
        }
    }
}
