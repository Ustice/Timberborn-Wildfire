using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveStudy
    {
        // Pine positions from the level patch at (35,3,3) in the disposable save.
        private static readonly string[] Patch = {
            ".....PPPPP.PPP", "..PPPPP.PPPP.P", "PPPPPPPP.PPPPP",
            "PPPPPPP.PP.PPP", "PPPPPP.PP.....", "PPP.PPPPP....."
        };

        // A second stand at (17,1,4) with ten consecutive pines in the ignition row.
        private static readonly string[] Connected = {
            ".P.PPPPPPPPPPP", ".P.PPPPPPPPPPP", ".PP.PPPPPPPPPP",
            "..PPPPPPPPPP.P", "..............", ".............."
        };

        public static void Run()
        {
            var dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            RunPatch(dir,Patch);
            RunPatch(Path.Combine(dir, "connected"),Connected);
        }

        private static void RunPatch(string dir, string[] rows)
        {
            Directory.CreateDirectory(dir);
            var source=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            foreach (int scale in new[]{2,4})
            foreach (string scenario in new[]{"wind","wet","gap","still","flood","late","wide","early"})
            {
                var shader=UnityEngine.Object.Instantiate(source);
                try
                {
                    using var file=File.CreateText(Path.Combine(dir,$"{scenario}-{scale}.csv"));
                    Simulate(shader,scale,scenario,rows,file);
                }
                finally { UnityEngine.Object.DestroyImmediate(shader); }
            }
        }

        private static double Water(string scenario, int x, int tick)
        {
            const double shallow = .2463977;
            if (scenario == "wide" && x == 8) return shallow;
            if (x != 7) return 0;
            return scenario switch
            {
                "flood" => 1.29252827,
                "early" when tick >= 4*40 => shallow,
                "late" when tick >= 8*40 => shallow,
                "wet" or "wide" => shallow,
                _ => 0
            };
        }

        private static void Simulate(ComputeShader shader,int scale,string scenario,string[] rows,TextWriter file)
        {
            const int count=16*8;
            var trees=new TreeFuel[count];
            var rates=new float[count];
            var previous=new float[count];
            var heat=new float[count];
            var ignition=new int[count];
            for(int z=0;z<6;z++)
            for(int x=0;x<14;x++)
                if(rows[z][x]=='P' && !(scenario=="gap" && x==6))
                    trees[x+1+16*(z+1)]=new TreeFuel();

            using var air=new AirVolume(AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute"),scale,AirScene.Still);
            air.Wind=scenario=="still" ? 0 : .85f;
            using var input=new ComputeBuffer(count,4);
            using var output=new ComputeBuffer(count,4);
            int k=shader.FindKernel("Exchange");
            shader.SetInt("Scale",scale);
            shader.SetFloat("Dt",AirVolume.StepSeconds);
            shader.SetBuffer(k,"Exposure",output);
            shader.SetBuffer(k,"Rate",input);
            file.WriteLine("tick,x,z,rate,fuel,heat,air,moisture");
            for(int t=0;t<2400;t++)
            {
                Array.Copy(rates,previous,count);
                for(int i=0;i<count;i++)
                {
                    var f=trees[i];
                    if(f==null) continue;
                    double water=Water(scenario,i%16,t);
                    double spark=t==40 && i==3+16*4 ? 1 : 0;
                    // One empty tile pads every side of the fixture.
                    float side=previous[i-1]+previous[i+1]+previous[i-16]+previous[i+16];
                    float corner=previous[i-17]+previous[i-15]+previous[i+15]+previous[i+17];
                    f.Step(water,spark+CanopyHeat.Incoming(f.Heat,heat[i],side,corner));
                    rates[i]=(float)f.Rate;
                    if(f.Rate>0 && ignition[i]==0) ignition[i]=t+1;
                    if(t%20==19) file.WriteLine(FormattableString.Invariant($"{t+1},{i%16},{i/16},{f.Rate:F4},{f.Remaining:F4},{f.Heat:F4},{heat[i]:F4},{f.Moisture:F4}"));
                }
                air.Step(24,0);
                input.SetData(rates);
                shader.SetBuffer(k,"Gas",air.Gas);
                bool sample=t%4==3;
                shader.SetInt("Sample",sample?1:0);
                shader.Dispatch(k,4,2,1);
                if(sample) output.GetData(heat);
            }
            Debug.Log($"GROVE {scale} {scenario} ignited {Array.FindAll(ignition,t=>t>0).Length}");
        }
    }
}
