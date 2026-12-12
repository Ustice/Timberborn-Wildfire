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
        private enum Test { Flood, WholeStand, Downwind }

        public static void Run() => Study(Test.Flood,"outcomes.csv");
        public static void Drying() => Study(Test.WholeStand,"drying.csv");
        public static void DownwindDrying() => Study(Test.Downwind,"downwind.csv");

        private static void Study(Test test, string filename)
        {
            string dir = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs = File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            using var file = File.CreateText(Path.Combine(dir,filename));
            file.WriteLine("start,tick,x,y,initial,remaining,rate");
            var times = test==Test.Flood ? new[]{-1,0,8,16,24,32,40} : new[]{0,2,4,6,8,12};
            foreach (int seconds in times) Trial(inputs,file,test,seconds);
        }

        private static void Trial(string[] inputs, TextWriter output, Test test, int seconds)
        {
            int start = test==Test.Flood ? seconds : -1;
            int preDryTicks = test==Test.Flood ? 0 : seconds*40;
            var air = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove = new GroveVolume(air,exchange);
            GrovePineStudy.Plant(inputs,grove.Fuel,"patch",true,true);
            // Only vary starting moisture. Precondition the fuel with no
            // external heat or water while leaving air and ignition unchanged.
            for (int t=0; t<preDryTicks; t++)
                for (int i=0; i<GroveFuel.Count; i++)
                    if (test!=Test.Downwind || i%GroveFuel.Width>7) grove.Fuel[i]?.Step(0);
            var water = new double[GroveFuel.Count];
            for (int tick=0; tick<=4800; tick++)
            {
                if (tick%40==0) Report(grove,output,seconds);
                if (tick==4800) break;
                if (start>=0 && (tick==start*40 || tick==(start+12)*40))
                    for (int i=7; i<water.Length; i+=GroveFuel.Width)
                        water[i]=tick==start*40 ? 1 : 0;
                grove.Step(water,.85f,tick==40 ? 67 : -1);
            }
            int intact=0, scorched=0, exhausted=0;
            for (int i=0; i<GroveFuel.Count; i++)
            {
                switch (grove.Fuel[i]?.Damage)
                {
                    case PineDamage.Intact: intact++; break;
                    case PineDamage.Scorched: scorched++; break;
                    case PineDamage.Exhausted: exhausted++; break;
                }
            }
            if (intact+scorched+exhausted!=59) throw new InvalidDataException("Missing pine");
            Debug.Log($"PINES {test} {seconds} intact={intact} scorched={scorched} exhausted={exhausted}");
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
