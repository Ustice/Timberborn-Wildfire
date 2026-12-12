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

        internal static void PlantConnected(GroveFuel fuel) => Plant(fuel,Connected,false);

        private static void Plant(GroveFuel fuel, string[] rows, bool gap)
        {
            for(int z=0;z<rows.Length;z++)
            for(int x=0;x<rows[z].Length;x++)
                if(rows[z][x]=='P' && !(gap && x==6))
                    fuel.Plant(x+1,z+1);
        }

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
                Export(path, scale, scenario, rows, new Coupling(160,GroveVolume.Interval,GroveVolume.Iterations));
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
            var atmosphere = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove = GroveVolume.Study(atmosphere,exchange,scale,settings.Interval,settings.Iterations);
            Plant(grove.Fuel,rows,scenario=="gap");
            using var file = File.CreateText(path);
            file.WriteLine("tick,x,z,rate,fuel,heat,nextDose,moisture");
            var water = new double[GroveFuel.Count];
            float wind = scenario=="still" ? 0 : .85f;
            for(int t=0;t<2400;t++)
            {
                for(int i=0;i<water.Length;i++)
                    water[i]=Water(scenario,i%GroveFuel.Width,t,settings.Delay);
                grove.Step(water,wind,t==40 ? 3+GroveFuel.Width*4 : -1);
                if (grove.Tick%20!=0) continue;
                for (int i=0;i<GroveFuel.Count;i++)
                {
                    var f=grove.Fuel[i];
                    if (f==null) continue;
                    file.WriteLine(FormattableString.Invariant($"{grove.Tick},{i%GroveFuel.Width},{i/GroveFuel.Width},{f.Rate:F4},{f.Remaining:F4},{f.Heat:F4},{grove.Transfer(i):F7},{f.Moisture:F4}"));
                }
            }
            Debug.Log($"GROVE completed {path}");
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

    }
}
