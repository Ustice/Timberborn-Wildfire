using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Remove contact abruptly to isolate heat left in the stand after drainage.
    public static class GrovePulse
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(dir);
            using var file=File.CreateText(Path.Combine(dir,"pulse.csv"));
            file.WriteLine("start_s,depth,duration_s,strip_burning_at_drain,first_return_s,peak_heat_at_drain,strip_spent,far_spent");
            foreach(int start in new[]{4,8})
            foreach(double depth in new[]{.25,1})
            foreach(int duration in new[]{0,1,2,4,8,12,16,24})
                Measure(file,start,depth,duration);
        }

        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");

        private static void Measure(TextWriter file, int start, double depth, int duration)
        {
            using var grove=new GroveVolume(Load("Atmosphere"),Load("Grove"));
            GroveStudy.PlantConnected(grove.Fuel);
            var water=new double[GroveFuel.Count];
            int drain=(start+duration)*40;
            int atDrain=0;
            double peak=0;
            double? firstReturn=null;
            bool quiet=false;
            for(int t=0;t<2400;t++)
            {
                if(t==start*40 || t==drain)
                    for(int i=7;i<water.Length;i+=GroveFuel.Width)
                        water[i]=t==drain ? 0 : depth;
                grove.Step(water,.85f,t==40 ? 67 : -1);
                if(grove.Tick<drain) continue;
                int burning=0;
                for(int i=7;i<water.Length;i+=GroveFuel.Width)
                {
                    var tree=grove.Fuel[i];
                    if(tree==null) continue;
                    if(tree.Rate>0) burning++;
                    if(grove.Tick==drain) peak=Math.Max(peak,tree.Heat);
                }
                if(grove.Tick==drain) atDrain=burning;
                if(burning==0) quiet=true;
                else if(quiet) firstReturn??=grove.Tick*TreeFuel.StepSeconds;
            }
            double strip=0,far=0;
            for(int i=0;i<water.Length;i++)
            {
                var tree=grove.Fuel[i];
                if(tree==null) continue;
                double spent=TreeFuel.Capacity-tree.Remaining;
                if(i%GroveFuel.Width==7) strip+=spent;
                if(i%GroveFuel.Width>7) far+=spent;
            }
            file.WriteLine(FormattableString.Invariant($"{start},{depth},{duration},{atDrain},{firstReturn:F3},{peak:F5},{strip:F5},{far:F5}"));
            file.Flush();
            Debug.Log($"GROVE pulse {start} {depth} {duration} {far}");
        }
    }
}
