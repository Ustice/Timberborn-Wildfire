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
            foreach (int scale in new[]{2,3,4})
            foreach (string scenario in new[]{"wind","wet","gap","still","flood","late","wide","early"})
            {
                var path = Path.Combine(dir,$"{scenario}-{scale}.csv");
                Export(path, scale, scenario, rows, new Coupling(160,4,24));
            }
        }

        private readonly struct Coupling
        {
            public readonly int Delay, Interval, Iterations;

            public Coupling(int delay, int interval, int iterations)
            {
                Delay = delay;
                Interval = interval;
                Iterations = iterations;
            }
        }

        public static void Sensitivity()
        {
            var dir = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(dir);
            var settings = new[] {
                new Coupling(120,4,24), new Coupling(140,4,24), new Coupling(160,4,24),
                new Coupling(180,4,24), new Coupling(200,4,24), new Coupling(160,1,24),
                new Coupling(160,8,24), new Coupling(160,4,64), new Coupling(160,1,64)
            };
            foreach (int scale in new[]{2,3,4})
            foreach (var test in settings)
            {
                string name = $"{scale}-{test.Delay}-{test.Interval}-{test.Iterations}.csv";
                Export(Path.Combine(dir,name),scale,"early",Connected,test);
            }
        }

        private static void Export(string path, int scale, string scenario, string[] rows, Coupling settings)
        {
            var source = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var shader = UnityEngine.Object.Instantiate(source);
            try
            {
                using var file = File.CreateText(path);
                Simulate(shader,scale,scenario,rows,file,settings);
            }
            finally { UnityEngine.Object.DestroyImmediate(shader); }
        }

        private static double Water(string scenario, int x, int tick, int delay)
        {
            const double shallow = .2463977;
            if (scenario == "wide" && x == 8) return shallow;
            if (x != 7) return 0;
            return scenario switch
            {
                "flood" => 1.29252827,
                "early" when tick >= delay => shallow,
                "late" when tick >= 8*40 => shallow,
                "wet" or "wide" => shallow,
                _ => 0
            };
        }

        private static void Simulate(ComputeShader shader,int scale,string scenario,string[] rows,TextWriter file, Coupling settings)
        {
            const int count=16*8;
            var trees=new TreeFuel[count];
            var rates=new Vector2[count];
            var previous=new float[count];
            var heat=new float[count];
            var ignition=new int[count];
            for(int z=0;z<6;z++)
            for(int x=0;x<14;x++)
                if(rows[z][x]=='P' && !(scenario=="gap" && x==6))
                    trees[x+1+16*(z+1)]=new TreeFuel();

            using var air=new AirVolume(AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute"),scale,AirScene.Still);
            air.Wind=scenario=="still" ? 0 : .85f;
            using var input=new ComputeBuffer(count,8);
            using var output=new ComputeBuffer(count,4);
            int k=shader.FindKernel("Exchange");
            shader.SetInt("Scale",scale);
            shader.SetFloat("Dt",AirVolume.StepSeconds);
            shader.SetBuffer(k,"Exposure",output);
            shader.SetBuffer(k,"Trees",input);
            shader.SetFloat("Absorption",.6f*AirVolume.StepSeconds);
            file.WriteLine("tick,x,z,rate,fuel,heat,air,moisture");
            for(int t=0;t<2400;t++)
            {
                for(int i=0;i<count;i++) previous[i]=rates[i].x;
                for(int i=0;i<count;i++)
                {
                    var f=trees[i];
                    if(f==null) {rates[i]=new Vector2(0,-1); continue;}
                    double water=Water(scenario,i%16,t,settings.Delay);
                    double spark=t==40 && i==3+16*4 ? 1 : 0;
                    // One empty tile pads every side of the fixture.
                    float side=previous[i-1]+previous[i+1]+previous[i-16]+previous[i+16];
                    float corner=previous[i-17]+previous[i-15]+previous[i+15]+previous[i+17];
                    f.Step(water,spark+heat[i]/settings.Interval+CanopyHeat.Incoming(f.Heat,0,side,corner));
                    rates[i]=new Vector2((float)f.Rate,(float)f.Heat);
                    if(f.Rate>0 && ignition[i]==0) ignition[i]=t+1;
                    if(t%20==19) file.WriteLine(FormattableString.Invariant($"{t+1},{i%16},{i/16},{f.Rate:F4},{f.Remaining:F4},{f.Heat:F4},{heat[i]:F4},{f.Moisture:F4}"));
                }
                air.Step(settings.Iterations,0);
                input.SetData(rates);
                shader.SetBuffer(k,"Gas",air.Gas);
                bool sample=(t+1)%settings.Interval==0;
                shader.SetInt("First",t%settings.Interval==0?1:0);
                shader.Dispatch(k,4,2,1);
                if(sample) output.GetData(heat);
            }
            Debug.Log($"GROVE {scale} {scenario} ignited {Array.FindAll(ignition,t=>t>0).Length}");
        }
    }
}
