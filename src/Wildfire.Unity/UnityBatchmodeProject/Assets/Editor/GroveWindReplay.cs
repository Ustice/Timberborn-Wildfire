using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveWindReplay
    {
        // Reconstruct the applied force from the raw native readings. Compare
        // every completed tick before writing any replay for the viewer.
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove=GroveVolume.WithWind(air,exchange);
            GrovePineStudy.Plant(File.ReadAllLines(Path.Combine(dir,"pines.csv")),grove.Fuel,"patch",true,true);
            var trace=File.ReadAllLines(Path.Combine(dir,"wind.csv"));
            if (trace.Length!=1201) throw new InvalidDataException("Expected 1200 complete samples");
            var water=new double[GroveFuel.Count];
            var dead=new bool[GroveFuel.Count];
            var output=new List<string>{"step,tile,rate,remaining"};
            int deaths=0;
            for (int n=1;n<trace.Length;n++)
            {
                string[] row=trace[n].Split(',');
                float Read(int i) => float.Parse(row[i],CultureInfo.InvariantCulture);
                var flow=new Vector2(Read(1),-Read(2))*Read(3);
                if (flow.x!=Read(4) || flow.y!=Read(5))
                    throw new InvalidDataException($"Wind mismatch at sample {n}");
                for (int j=0;j<4;j++) grove.Step(water,flow,grove.Tick==40 ? 67 : -1);
                int burning=0;
                double spent=0,right=0;
                var lost=new List<int>();
                for (int i=0;i<GroveFuel.Count;i++)
                {
                    var pine=grove.Fuel[i];
                    if (pine==null) continue;
                    spent+=pine.Spent;
                    if (i%GroveFuel.Width>7) right+=pine.Spent;
                    if (pine.Rate>0) burning++;
                    if (pine.Damage==PineDamage.Exhausted && !dead[i])
                    {
                        lost.Add(i);
                        dead[i]=true;
                        deaths++;
                    }
                    if (pine.Rate>0 || lost.Contains(i))
                        output.Add(FormattableString.Invariant($"{grove.Tick},{i},{pine.Rate:R},{pine.Remaining:R}"));
                }
                var actual=FormattableString.Invariant($"{burning},{spent:F6},{right:F6},{string.Join(" ",lost)}");
                if (int.Parse(row[0])!=grove.Tick || actual!=string.Join(",",row,6,4))
                    throw new InvalidDataException($"Mismatch at step {grove.Tick}. Got {actual}, expected {trace[n]}");
            }
            File.WriteAllLines(Path.Combine(dir,"wind-trees.csv"),output);
            Debug.Log($"WIND matched {grove.Tick/4} samples and {deaths} native deaths");
        }
    }
}
