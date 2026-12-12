using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Paired five-minute trials. A suppression run is identical to its dry
    // control up to first flame in the strip, including the trigger tick.
    public static class GroveSweep
    {
        private const int Samples=500;
        private static readonly int[] Offsets={10,0,8,13,12,2,11,6,9,14,7,1,4,3,5};

        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var pines=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var windows=File.ReadAllLines(Path.Combine(dir,"windows.csv"));
            var wind=File.ReadLines(Path.Combine(dir,"wind.csv")).Skip(1).Select(line=>
            {
                var row=line.Split(',');
                float Read(int i) => float.Parse(row[i],CultureInfo.InvariantCulture);
                return new Vector2(Read(1),-Read(2))*Read(3);
            }).ToArray();
            var curve=File.ReadLines(Path.Combine(dir,"water-curve.csv")).Skip(1)
                .Select(line=>line.Split(',').Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray()).ToArray();
            var stand=new GroveFuel();
            GrovePineStudy.Plant(pines,stand,"patch",true,true);
            // Sample the reference, a strip tree and a far-side tree first.
            var seeds=Enumerable.Range(0,GroveFuel.Count).Where(i=>stand[i]!=null)
                .OrderBy(i=>i==67 ? -3 : i==23 ? -2 : i==44 ? -1 : i*47%131).ToArray();
            if (seeds.Length!=59 || wind.Length!=1200 || curve.Length!=140)
                throw new InvalidDataException("Unexpected sweep inputs");
            using var file=new StreamWriter(new FileStream(Path.Combine(dir,"sweep.csv"),
                FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            file.WriteLine("tile,offset_s,outlet_s,trigger_tick,ignited,dead,burning,peak,spent,dead_tiles");
            int cases=0, triggered=0;
            foreach (int seed in seeds)
            {
                foreach (int w in Offsets)
                {
                    int first=Trial(seed,w,0,0);
                    if (first>0)
                    {
                        Trial(seed,w,1,first);
                        Trial(seed,w,2,first);
                        triggered++;
                    }
                    cases++;
                    file.Flush();
                }
                Debug.Log($"SWEEP {cases} cases, {triggered} paired interventions, last seed {seed}");
            }

            int Trial(int seed,int window,int mode,int expected)
            {
                using var grove=GroveVolume.WithWind(air,exchange);
                GrovePineStudy.Plant(pines,grove.Fuel,"patch",true,true);
                var water=new double[GroveFuel.Count];
                int first=0,peak=0,burning=0;
                for (int n=0;n<Samples;n++)
                {
                    if (mode>0 && first>0)
                    {
                        int k=n-first;
                        double depth=k<curve.Length ? curve[k][mode] : 0;
                        for (int i=7;i<water.Length;i+=GroveFuel.Width) water[i]=depth;
                    }
                    for (int j=0;j<4;j++)
                        grove.Step(water,wind[window*50+n],grove.Tick==40 ? seed : -1);
                    burning=0;
                    foreach (int i in seeds)
                    {
                        if (grove.Fuel[i].Rate<=0) continue;
                        burning++;
                        if (first==0 && i%GroveFuel.Width==7) first=n+1;
                    }
                    peak=Math.Max(peak,burning);
                }
                if (mode>0 && first!=expected) throw new InvalidDataException("Trigger diverged before treatment");
                int hits=seeds.Count(i=>grove.Fuel[i].Spent>0);
                var lost=seeds.Where(i=>grove.Fuel[i].Damage==PineDamage.Exhausted).OrderBy(i=>i).ToArray();
                double spent=seeds.Sum(i=>grove.Fuel[i].Spent);
                int delay=mode==0 ? 0 : mode==1 ? 12 : 72;
                string metrics=FormattableString.Invariant($"{hits},{lost.Length},{burning},{peak},{spent:F6}");
                if (seed==67 && mode==0 && windows[window+1]!=$"native,{window*30},{metrics}")
                    throw new InvalidDataException($"Reference mismatch at window {window}: {metrics}");
                file.WriteLine($"{seed},{window*30},{delay},{first},{metrics},{string.Join(" ",lost)}");
                return first;
            }
        }
    }
}
