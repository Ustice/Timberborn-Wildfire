using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Follow all matched releases from sparks outside the channel. Preserve
    // the first five minutes, mark the end of the continuous wind recording,
    // then cycle to its beginning to give every trial the same horizon.
    public static class GroveFollowup
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var pines=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var wind=File.ReadLines(Path.Combine(dir,"wind.csv")).Skip(1).Select(line=>
            {
                var row=line.Split(',');
                float Read(int i) => float.Parse(row[i],CultureInfo.InvariantCulture);
                return new Vector2(Read(1),-Read(2))*Read(3);
            }).ToArray();
            var curve=File.ReadLines(Path.Combine(dir,"water-curve.csv")).Skip(1)
                .Select(line=>line.Split(',').Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray()).ToArray();
            var runs=File.ReadLines(Path.Combine(dir,"sweep.csv")).Skip(1)
                .Select(line=>line.Split(',')).Where(r=>int.Parse(r[0])%16!=7 && int.Parse(r[3])>0).ToArray();
            if (wind.Length!=1200 || runs.Length!=183 || curve.Length!=140 || GroveCooling.Interval!=GroveVolume.Interval)
                throw new InvalidDataException("Unexpected follow-up inputs");
            using var file=new StreamWriter(new FileStream(Path.Combine(dir,"follow.csv"),
                FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            file.WriteLine("tile,offset_s,outlet_s,trigger_tick,tick,ignited,dead,burning,peak,spent,dead_tiles,last_flame,cold,air_heat,limit");
            var dose=new float[GroveFuel.Count];
            var gas=new Vector2[16*12*8*GroveVolume.Scale*GroveVolume.Scale*GroveVolume.Scale];
            int count=0;
            foreach (var row in runs)
            {
                int seed=int.Parse(row[0]), offset=int.Parse(row[1])*5/3, delay=int.Parse(row[2]), expected=int.Parse(row[3]);
                using var grove=GroveVolume.WithWind(air,exchange);
                GrovePineStudy.Plant(pines,grove.Fuel,"patch",true,true);
                var trees=Enumerable.Range(0,GroveFuel.Count).Where(i=>grove.Fuel[i]!=null).ToArray();
                var water=new double[GroveFuel.Count];
                int first=0,peak=0,burning=0,last=0,cold=0;
                var cooling=new GroveCooling();
                double measured=0,limit=0,atRest=0;
                for (int n=0;n<wind.Length;n++)
                {
                    if (delay!=0 && first>0)
                    {
                        int k=n-first;
                        double depth=k<curve.Length ? curve[k][delay==12 ? 1 : 2] : 0;
                        for (int i=7;i<water.Length;i+=GroveFuel.Width) water[i]=depth;
                    }
                    for (int j=0;j<4;j++)
                        grove.Step(water,wind[(offset+n)%wind.Length],grove.Tick==40 ? seed : -1);
                    burning=0;
                    foreach (int i in trees)
                    {
                        if (grove.Fuel[i].Rate<=0) continue;
                        burning++;
                        if (first==0 && i%GroveFuel.Width==7) first=n+1;
                    }
                    peak=Math.Max(peak,burning);
                    if (burning>0) last=n+1;
                    if (cold==0)
                    {
                        for (int i=0;i<dose.Length;i++) dose[i]=grove.Transfer(i);
                        if (cooling.CanEnd(grove.Tick,grove.Fuel,dose) && grove.Tick>40)
                        {
                            cold=n+1;
                            limit=cooling.AirHeatLimit;
                            atRest=trees.Sum(i=>grove.Fuel[i].Spent);
                            // Only the audit downloads the field. The estimator does not.
                            grove.Gas.GetData(gas);
                            foreach (var cell in gas)
                            {
                                if (!(cell.y>=0)) throw new InvalidDataException("Invalid temperature");
                                measured+=cell.y;
                            }
                            measured/=GroveVolume.Scale*GroveVolume.Scale*GroveVolume.Scale;
                            if (measured>limit+1e-6) throw new InvalidDataException($"Heat {measured} exceeded limit {limit}");
                        }
                    }
                    int tick=n+1;
                    if (tick!=500 && tick!=wind.Length-offset && tick!=wind.Length) continue;
                    int hits=trees.Count(i=>grove.Fuel[i].Spent>0);
                    var lost=trees.Where(i=>grove.Fuel[i].Damage==PineDamage.Exhausted).ToArray();
                    double spent=trees.Sum(i=>grove.Fuel[i].Spent);
                    if (cold!=0 && (last>=cold || spent!=atRest))
                        throw new InvalidDataException($"Fuel changed after cooling at {seed}/{offset}/{delay}");
                    string metrics=FormattableString.Invariant($"{hits},{lost.Length},{burning},{peak},{spent:F6},{string.Join(" ",lost)}");
                    if (first!=expected || (tick==500 && metrics!=string.Join(",",row,4,6)))
                        throw new InvalidDataException($"Reference mismatch at {seed}/{offset}/{delay}: {metrics} vs {string.Join(",",row)}");
                    file.WriteLine(FormattableString.Invariant($"{seed},{row[1]},{delay},{first},{tick},{metrics},{last},{cold},{measured:R},{limit:R}"));
                }
                if (++count%3==0)
                {
                    file.Flush();
                    Debug.Log($"FOLLOW {count/3} pairs verified through 720 seconds");
                }
            }
        }
    }
}
