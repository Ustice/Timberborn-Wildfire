using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveWindFactors
    {
        // Switch one directional change at a time in isolated shader copies.
        // Never edit the source shader or reuse another asset's path.
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            string source=File.ReadAllText(Path.Combine(Application.dataPath,"Atmosphere.compute"));
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var pines=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var water=new double[GroveFuel.Count];
            string[] parts=source.Split(new[]{"#if defined(WIND_GROVE)"},StringSplitOptions.None);
            if (parts.Length!=6 || !parts[2].Contains("c.x<0 || c.z<0") ||
                !parts[3].Contains("v.x=Wind;") || !parts[4].Contains("body.z=1.5") ||
                !parts[5].Contains("c.x>=Size.x"))
                throw new InvalidDataException("Check wind branches before running study");
            using var file=File.CreateText(Path.Combine(dir,"factors.csv"));
            file.WriteLine("inlet,outlet,drag,tick,burning,ignited,dead,spent");
            for (int mask=0;mask<8;mask++)
            {
                string path=AssetDatabase.GenerateUniqueAssetPath("Assets/Editor/TempWindFactor.compute");
                string Branch(int bit) => (mask&bit)!=0 ? "#if defined(WIND_GROVE)" : "#if 0";
                var code=parts[0]+"#if defined(WIND_GROVE)"+parts[1]+Branch(1)+parts[2]+
                    Branch(2)+parts[3]+Branch(4)+parts[4]+Branch(2)+parts[5];
                try
                {
                    File.WriteAllText(path,code);
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    var air=AssetDatabase.LoadAssetAtPath<ComputeShader>(path);
                    if (air==null || !air.IsSupported(air.FindKernel("Predict")))
                        throw new InvalidDataException($"Failed to compile variant {mask}");
                    using var grove=GroveVolume.WithWind(air,exchange);
                    GrovePineStudy.Plant(pines,grove.Fuel,"patch",true,true);
                    for (int i=0;i<2000;i++)
                    {
                        grove.Step(water,.85f,i==40 ? 67 : -1);
                        if (grove.Tick%40!=0) continue;
                        var trees=Enumerable.Range(0,GroveFuel.Count).Select(j=>grove.Fuel[j]).Where(f=>f!=null).ToArray();
                        int burning=trees.Count(f=>f.Rate>0);
                        int ignited=trees.Count(f=>f.Spent>0);
                        int dead=trees.Count(f=>f.Damage==PineDamage.Exhausted);
                        double spent=trees.Sum(f=>f.Spent);
                        file.WriteLine(FormattableString.Invariant($"{mask&1},{mask>>1&1},{mask>>2&1},{grove.Tick},{burning},{ignited},{dead},{spent:F6}"));
                        if (grove.Tick!=2000) continue;
                        if ((mask==0 && (ignited!=48 || dead!=45)) || (mask==7 && (ignited!=19 || dead!=16)))
                            throw new InvalidDataException($"Control {mask} changed. Recheck fixed-wind baselines.");
                        Debug.Log($"FACTOR {mask} ignited={ignited} dead={dead} spent={spent:F6}");
                    }
                    file.Flush();
                }
                finally { AssetDatabase.DeleteAsset(path); }
            }
        }
    }
}
