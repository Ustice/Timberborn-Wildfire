using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Reset the original living cohort and air every time. Only move the
    // five-minute weather window, never loop it or age the trees beforehand.
    public static class GroveWindWindows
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
            if (wind.Length!=1200) throw new InvalidDataException("Expected 720 game seconds");
            using var file=File.CreateText(Path.Combine(dir,"windows.csv"));
            file.WriteLine("source,offset_s,elapsed_s,wind_x,wind_z,burning,ignited,exhausted,spent");
            for (int offset=0;offset<=700;offset+=50) Trial("native",offset);
            Trial("calm",0);
            Trial("fixed",0);
            Trial("legacy",0);

            void Trial(string source,int offset)
            {
                using var grove=source=="legacy" ? new GroveVolume(air,exchange) : GroveVolume.WithWind(air,exchange);
                GrovePineStudy.Plant(pines,grove.Fuel,"patch",true,true);
                var water=new double[GroveFuel.Count];
                int peak=0;
                for (int n=0;n<500;n++)
                {
                    var flow=source=="native" ? wind[n+offset] :
                        source=="calm" ? Vector2.zero : Vector2.right*.85f;
                    for (int j=0;j<4;j++) grove.Step(water,flow,grove.Tick==40 ? 67 : -1);
                    int burning=0,ignited=0,dead=0;
                    double spent=0;
                    for (int i=0;i<GroveFuel.Count;i++)
                    {
                        var tree=grove.Fuel[i];
                        if (tree==null) continue;
                        if (tree.Rate>0) burning++;
                        if (tree.Spent>0) ignited++;
                        if (tree.Damage==PineDamage.Exhausted) dead++;
                        spent+=tree.Spent;
                    }
                    peak=Math.Max(peak,burning);
                    file.WriteLine(FormattableString.Invariant($"{source},{offset*.6:F0},{(n+1)*.6:F1},{flow.x:R},{flow.y:R},{burning},{ignited},{dead},{spent:F6}"));
                    if (n==499) Debug.Log($"WINDOW {source} {offset*.6:F0}s peak={peak} ignited={ignited} dead={dead} burning={burning}");
                }
            }
        }
    }
}
