using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Wildfire.Core;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    public static class TreeStudy
    {
        public static void Capture()
        {
            Run();
            foreach (var water in new[] {WaterTrial.Overhead, WaterTrial.Shallow, WaterTrial.Immersion})
                Capture(water);
        }

        private static void Capture(WaterTrial water)
        {
            using var trial = new TreeTrial(water);
            var path = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            using var wide = File.Create(Path.Combine(path,$"{water}-wide.rgba"));
            using var close = File.Create(Path.Combine(path,$"{water}-close.rgba"));
            var old = RenderTexture.active;
            var image = new Texture2D(PlumeView.Width,PlumeView.Height,TextureFormat.RGBA32,false,true);
            try
            {
                var clock = Stopwatch.StartNew();
                for(int i=0;i<360;i++)
                {
                    trial.Step();
                    trial.Step();
                    foreach (bool near in new[]{false,true})
                    {
                        RenderTexture.active = trial.View.Draw(trial,near);
                        image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
                        (near ? close : wide).Write(image.GetRawTextureData());
                    }
                }
                Debug.Log($"TREE paired capture ms/frame {clock.Elapsed.TotalMilliseconds/360}");
            }
            finally
            {
                RenderTexture.active = old;
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        public static void Run()
        {
            var path = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            using var table = new StreamWriter(Path.Combine(path,"tree.csv"));
            table.WriteLine("trial,fraction,tick,depth,fuel,heat,moisture,rate,smoke,ash,escaped,error,ashContaminant,airContaminant,escapedContaminant,ashX,ms");
            foreach (WaterTrial water in Enum.GetValues(typeof(WaterTrial)))
                Study(water,0,table);
            Study(WaterTrial.Immersion,.65,table);
        }

        private static void Study(WaterTrial water, double fraction, StreamWriter table)
        {
            using var trial = new TreeTrial(water);
            var v = trial.Air;
            var gas = new Vector2[v.Count];
            var ledger = new Vector4[v.Count];
            var ash = new float[trial.Ash.count];
            var clock = new Stopwatch();
            var f = trial.Fuel;
            for(int n=0;n<36;n++)
            {
                clock.Restart();
                for(int j=0;j<20;j++) trial.Step();
                v.Gas.GetData(gas,0,0,1);
                clock.Stop();
                v.Gas.GetData(gas);
                v.Budget.GetData(ledger);
                trial.Ash.GetData(ash);
                double dv = v.H*v.H*v.H;
                double air = gas.Sum(q=>(double)q.x)*dv;
                double escaped = ledger.Sum(q=>(double)q.y)*dv;
                double residue = ash.Sum(a=>(double)a);
                double x = ash.Select((a,i)=>a*(i%v.Width+.5)*v.H).Sum()/Math.Max(residue,1e-12);
                if (water == WaterTrial.Overhead && (trial.Contact != 0 || f.Moisture != 0))
                    throw new InvalidDataException("Overhead water reached the tree");
                if (water == WaterTrial.Immersion && ((v.Tick == 360 && f.Rate <= 0) ||
                    (v.Tick >= 380 && (f.Rate != 0 || f.Remaining <= 0))))
                    throw new InvalidDataException("Unexpected immersion response");
                double error = f.Remaining+air+escaped+residue-TreeFuel.Capacity;
                if (!(Math.Abs(error)<.0001) || ash.Any(a=>a<0) || gas.Any(a=>a.x<0))
                    throw new InvalidDataException($"Balance {water} {v.Tick} {error}");
                table.WriteLine(FormattableString.Invariant($"{water},{fraction},{v.Tick},{trial.Depth},{f.Remaining:F7},{f.Heat:F6},{f.Moisture:F6},{f.Rate:F6},{air:F7},{residue:F7},{escaped:F7},{error:E5},{residue*fraction:F7},{air*fraction:F7},{escaped*fraction:F7},{x:F3},{clock.Elapsed.TotalMilliseconds/20:F4}"));
            }
            Debug.Log($"TREE {water} remaining {f.Remaining} heat {f.Heat}");
        }
    }
}
