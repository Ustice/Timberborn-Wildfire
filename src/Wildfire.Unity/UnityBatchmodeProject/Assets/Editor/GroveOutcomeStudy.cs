using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Each intervention covers the same strip for 12 solver seconds.
    // Native water demand and drainage are outside this comparison.
    public static class GroveOutcomeStudy
    {
        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs = File.ReadAllLines(Path.Combine(dir, "pines.csv"));
            using var file = File.CreateText(Path.Combine(dir, "outcomes.csv"));
            file.WriteLine("start,tick,x,y,initial,remaining,rate");
            foreach (int start in new[]{-1,0,8,16,24,32,40})
                Trial(inputs,file,start);
        }

        private static void Trial(string[] inputs, TextWriter output, int start)
        {
            var air = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove = new GroveVolume(air,exchange);
            GrovePineStudy.Plant(inputs,grove.Fuel,"patch",true,true);
            var water = new double[GroveFuel.Count];
            for (int tick=0; tick<=4800; tick++)
            {
                if (tick%40==0) Report(grove,output,start);
                if (tick==4800) break;
                if (start>=0 && (tick==start*40 || tick==(start+12)*40))
                    for (int i=7; i<water.Length; i+=GroveFuel.Width)
                        water[i]=tick==start*40 ? 1 : 0;
                grove.Step(water,.85f,tick==40 ? 67 : -1);
            }
            Debug.Log($"PINES outcome {start}");
        }

        private static void Report(GroveVolume grove, TextWriter output, int start)
        {
            for (int i=0; i<GroveFuel.Count; i++)
            {
                var tree=grove.Fuel[i];
                if (tree==null) continue;
                int x=i%GroveFuel.Width, y=i/GroveFuel.Width;
                output.WriteLine(FormattableString.Invariant($"{start},{grove.Tick},{x},{y},{tree.Initial:R},{tree.Remaining:R},{tree.Rate:R}"));
            }
        }
    }
}
