using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Counterfactual clearings, all cut wood removed before the spark. No
    // claims about worker routing, harvest time or the value of that wood.
    public static class GroveRidgeWindows
    {
        public static void Run()
        {
            var dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
            var stand=File.ReadAllLines(Path.Combine(dir,"ridge.csv")).Skip(1).ToArray();
            var heights=GroveReliefStudy.ReadTerrain(dir);
            var flat=Enumerable.Repeat(3,GroveFuel.Count).ToArray();
            var wind=File.ReadLines(Path.Combine(dir,"wind.csv")).Skip(1).Select(line=>
            {
                var row=line.Split(',');
                float Read(int i)=>float.Parse(row[i],CultureInfo.InvariantCulture);
                return new Vector2(Read(1),-Read(2))*Read(3);
            }).ToArray();
            if (wind.Length!=1200 || stand.Length!=66) throw new InvalidDataException("Wrong study inputs");
            using var results=File.CreateText(Path.Combine(dir,"clearings.csv"));
            using var events=File.CreateText(Path.Combine(dir,"events.csv"));
            results.WriteLine("offset,seed,plan,cut,ignited,exhausted,burning,spent");
            events.WriteLine("offset,seed,plan,tile,tick,lit,exhausted");
            for (int offset=0;offset<=700;offset+=50)
            {
                foreach (int seed in new[]{21,22})
                {
                    Trial(offset,seed,"flat",flat);
                    Trial(offset,seed,"stand",heights);
                }
                Trial(offset,22,"east",heights,23);
                Trial(offset,22,"north",heights,38);
                Trial(offset,22,"corner",heights,23,38);
                Trial(offset,22,"line",heights,23,24);
                results.Flush();
                events.Flush();
                Debug.Log($"RIDGE window {offset*.6:F0} complete");
            }

            void Trial(int offset,int seed,string plan,int[] terrain,params int[] cut)
            {
                using var grove=GroveVolume.WithTerrain(air,exchange,terrain,3);
                var rows=stand.Where(line=>
                {
                    var fields=line.Split(',');
                    int tile=int.Parse(fields[1])+16*int.Parse(fields[2]);
                    if (!cut.Contains(tile)) return true;
                    if (fields[3]!="1" || fields[4]!="0") throw new InvalidDataException("Expected mature tree");
                    return false;
                }).ToArray();
                GrovePineStudy.Plant(rows,grove.Fuel,"ridge",true,true);
                var pines=Enumerable.Range(0,GroveFuel.Count).Where(i=>grove.Fuel[i]!=null).ToArray();
                if (pines.Length!=66-cut.Length || !pines.Contains(seed)) throw new InvalidDataException("Unexpected clearing");
                var tag=new float[GroveFuel.Count];
                tag[seed]=1;
                grove.TrackFallout(shader,tag);
                var water=new double[GroveFuel.Count];
                var previous=new (bool Lit,bool Lost)[GroveFuel.Count];
                for (int t=1;t<=500;t++)
                {
                    for (int step=0;step<GroveVolume.Interval;step++)
                        grove.Step(water,wind[offset+t-1],grove.Tick==40 ? seed : -1);
                    foreach (int i in pines)
                    {
                        var tree=grove.Fuel[i];
                        var next=(Lit:tree.Rate>0,Lost:tree.Damage==PineDamage.Exhausted);
                        if (previous[i]==next) continue;
                        events.WriteLine($"{offset*3/5},{seed},{plan},{i},{t},{(next.Lit?1:0)},{(next.Lost?1:0)}");
                        previous[i]=next;
                    }
                }
                int ignited=pines.Count(i=>grove.Fuel[i].Spent>0);
                int lost=previous.Count(s=>s.Lost);
                int burning=previous.Count(s=>s.Lit);
                double spent=pines.Sum(i=>grove.Fuel[i].Spent);
                results.WriteLine(FormattableString.Invariant($"{offset*3/5},{seed},{plan},{cut.Length},{ignited},{lost},{burning},{spent:R}"));
            }
        }
    }
}
