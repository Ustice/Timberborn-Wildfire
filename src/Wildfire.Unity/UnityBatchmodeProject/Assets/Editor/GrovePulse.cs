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
        public static void Run() => Export(false);
        public static void ReleaseControls() => Export(true);

        // The native trace has aggregate contact only. Test whether its mean
        // is enough to recover the outcome, without claiming per-tree parity.
        public static void MeanContact()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            using var file=File.CreateText(Path.Combine(dir,"mean.csv"));
            file.WriteLine("mode,tick,total_spent,far_spent");
            foreach(string mode in new[]{"early","late"})
            {
                using var grove=new GroveVolume(Load("Atmosphere"),Load("Grove"));
                GroveStudy.PlantConnected(grove.Fuel);
                var water=new double[GroveFuel.Count];
                foreach(string line in File.ReadLines(Path.Combine(dir,mode+".trace")))
                {
                    var row=line.Split(' ');
                    if(int.Parse(row[1])!=grove.Tick+24) throw new InvalidDataException(line);
                    double contact=double.Parse(row[2],System.Globalization.CultureInfo.InvariantCulture)/4;
                    for(int i=7;i<water.Length;i+=GroveFuel.Width) water[i]=contact;
                    for(int t=0;t<24;t++) grove.Step(water,.85f,grove.Tick==40 ? 67 : -1);
                    double total=0, far=0;
                    for(int i=0;i<water.Length;i++)
                    {
                        var tree=grove.Fuel[i];
                        if(tree==null) continue;
                        double spent=TreeFuel.Capacity-tree.Remaining;
                        total+=spent;
                        if(i%GroveFuel.Width>7) far+=spent;
                    }
                    file.WriteLine(FormattableString.Invariant($"{mode},{grove.Tick},{total:F6},{far:F6}"));
                }
                if(grove.Tick!=2400) throw new InvalidDataException(mode);
            }
        }

        private static void Export(bool release)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(dir);
            using var file=File.CreateText(Path.Combine(dir,release ? "release.csv" : "pulse.csv"));
            file.WriteLine("start_s,depth,duration_s,strip_burning_at_drain,first_return_s,peak_heat_at_drain,strip_spent,far_spent");
            if (release)
            {
                // The game can issue an intervention only every 24 steps.
                Measure(file,144,1,12);
                Measure(file,312,1,12);
                return;
            }
            foreach(int start in new[]{4,8})
            foreach(double depth in new[]{.25,1})
            foreach(int duration in new[]{0,1,2,4,8,12,16,24})
                Measure(file,start*40,depth,duration);
        }

        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");

        private static void Measure(TextWriter file, int start, double depth, int duration)
        {
            using var grove=new GroveVolume(Load("Atmosphere"),Load("Grove"));
            GroveStudy.PlantConnected(grove.Fuel);
            var water=new double[GroveFuel.Count];
            int drain=start+duration*40;
            int atDrain=0;
            double peak=0;
            double? firstReturn=null;
            bool quiet=false;
            for(int t=0;t<2400;t++)
            {
                if(t==start || t==drain)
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
            file.WriteLine(FormattableString.Invariant($"{start/40.0},{depth},{duration},{atDrain},{firstReturn:F3},{peak:F5},{strip:F5},{far:F5}"));
            file.Flush();
            Debug.Log($"GROVE pulse {start} {depth} {duration} {far}");
        }
    }
}
