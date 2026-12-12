using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Hold biomass, moisture, wind, roof and perturbation reference fixed.
    // Only soil elevation and the corresponding vertical crown positions change.
    public static class GroveRidgeStudy
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var stand=File.ReadAllLines(Path.Combine(dir,"ridge.csv"));
            var terrain=GroveReliefStudy.ReadTerrain(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            if (winds.Length!=800 || terrain.Length!=128) throw new InvalidDataException("Wrong ridge inputs");
            var flat=Enumerable.Repeat(3,128).ToArray();
            foreach (int seed in new[]{101,21,22})
            {
                Trial(dir,"flat",seed,stand,flat,winds);
                Trial(dir,"ridge",seed,stand,terrain,winds);
            }
        }

        // Compare the same trees with heat transfer through air suppressed.
        // The direct path alone cannot model wind or rising heat.
        public static void Direct()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var stand=File.ReadAllLines(Path.Combine(dir,"ridge.csv"));
            var heights=Array.ConvertAll(GroveReliefStudy.ReadTerrain(dir),h=>checked((byte)h));
            var water=new double[GroveFuel.Count];
            var zero=new float[GroveFuel.Count];
            using var rows=File.CreateText(Path.Combine(dir,"direct.csv"));
            rows.WriteLine("seed,terrain,tile,first,spent,exhausted");
            foreach (int seed in new[]{101,21,22})
            foreach (bool terrain in new[]{false,true})
            {
                var fuel=terrain ? new GroveFuel(heights) : new GroveFuel();
                GrovePineStudy.Plant(stand,fuel,"ridge",true,true);
                var pines=Enumerable.Range(0,GroveFuel.Count).Where(i=>fuel[i]!=null).ToArray();
                var first=new int[GroveFuel.Count];
                for (int t=0;t<3200;t++)
                {
                    fuel.Step(water,zero,t==40 ? seed : -1);
                    foreach (int i in pines)
                        if (first[i]==0 && fuel[i].Spent>0) first[i]=t+1;
                }
                foreach (int i in pines)
                    rows.WriteLine(FormattableString.Invariant($"{seed},{terrain},{i},{first[i]},{fuel[i].Spent:R},{fuel[i].Damage==PineDamage.Exhausted}"));
                Debug.Log($"RIDGE direct {terrain} spark {seed} exhausted {pines.Count(i=>fuel[i].Damage==PineDamage.Exhausted)} active {pines.Count(i=>fuel[i].Rate>0)}");
            }
        }

        public static void Clearings()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var stand=File.ReadAllLines(Path.Combine(dir,"ridge.csv"));
            var terrain=GroveReliefStudy.ReadTerrain(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            Trial(dir,"corner",22,stand,terrain,winds,23,38);
            Trial(dir,"line",22,stand,terrain,winds,23,24);
            Trial(dir,"east",22,stand,terrain,winds,23);
            Trial(dir,"north",22,stand,terrain,winds,38);
        }

        private static void Trial(string dir,string mode,int seed,string[] stand,int[] heights,Vector2[] winds,
            params int[] clear)
        {
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
            using var grove=GroveVolume.WithTerrain(air,exchange,heights,3);
            GrovePineStudy.Plant(stand,grove.Fuel,"ridge",true,true);
            foreach (int tile in clear) grove.Fuel.ClearBeforeStart(tile);
            var pines=Enumerable.Range(0,GroveFuel.Count).Where(i=>grove.Fuel[i]!=null).ToArray();
            if (pines.Length!=66-clear.Length || !pines.Contains(seed) || pines.Any(i=>heights[i]<3))
                throw new InvalidDataException("Expected a two-level pine stand");
            var sources=new float[GroveFuel.Count];
            sources[seed]=1;
            var ash=grove.TrackFallout(shader,sources);
            var columns=new Vector4[ash.Columns.count];
            var water=new double[GroveFuel.Count];
            string path=Path.Combine(dir,$"{mode}-{seed}");
            Directory.CreateDirectory(path);
            using var rows=File.CreateText(Path.Combine(path,"trees.csv"));
            using var ground=File.CreateText(Path.Combine(path,"deposits.csv"));
            rows.WriteLine("step,tile,water,heat,moisture,rate,spent,next_dose");
            ground.WriteLine("tick,x,y,ash,tagged");
            int crossed=0;
            for (int t=1;t<=winds.Length;t++)
            {
                for (int step=0;step<GroveVolume.Interval;step++)
                    grove.Step(water,winds[t-1],grove.Tick==40 ? seed : -1);
                foreach (int i in pines)
                {
                    var tree=grove.Fuel[i];
                    if (crossed==0 && tree.Spent>0 && heights[i]!=heights[seed]) crossed=t;
                    rows.WriteLine(FormattableString.Invariant($"{grove.Tick},{i},0,{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R},{tree.Spent:R},{grove.Transfer(i):R}"));
                }
                if (t%50!=0) continue;
                ash.Columns.GetData(columns);
                for (int i=0;i<GroveFuel.Count;i++)
                {
                    var (mass,part)=GroveFallout.Deposit(columns,i);
                    if (heights[i]==0) mass=part=0;
                    if (!(mass>=0 && part>=0 && part<=mass+1e-5)) throw new InvalidDataException("Bad ash balance");
                    ground.WriteLine(FormattableString.Invariant($"{t},{i%16},{i/16},{mass:R},{part:R}"));
                }
            }
            var spent=pines.Sum(i=>grove.Fuel[i].Spent);
            var dead=pines.Where(i=>grove.Fuel[i].Damage==PineDamage.Exhausted).ToArray();
            int active=pines.Count(i=>grove.Fuel[i].Rate>0);
            Debug.Log($"RIDGE {mode} spark {seed} spent {spent:F6} exhausted {dead.Length} higher {dead.Count(i=>heights[i]==4)} active {active} crossed {crossed}");
        }
    }
}
