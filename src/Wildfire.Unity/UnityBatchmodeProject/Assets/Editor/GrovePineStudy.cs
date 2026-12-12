using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GrovePineStudy
    {
        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs = File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            using var file = File.CreateText(Path.Combine(dir,"growth.csv"));
            using var extended = File.CreateText(Path.Combine(dir,"growth120.csv"));
            const string header = "stand,growth,living_moisture,initial,spent,far_spent,ignited,first_far_s";
            file.WriteLine(header);
            extended.WriteLine(header);
            foreach (string stand in new[]{"connected","patch"})
            foreach (bool growth in new[]{false,true})
            foreach (bool living in new[]{false,true})
                Trial(inputs,file,extended,stand,growth,living);
        }

        internal static void Plant(string[] inputs, GroveFuel fuel, string stand, bool growth, bool living)
        {
            foreach (string row in inputs)
            {
                string[] fields = row.Split(',');
                if (fields[0] != stand) continue;
                float size = growth ? float.Parse(fields[3],CultureInfo.InvariantCulture) : 1;
                var pine = TreeFuel.InitialPine(size,!living || fields[4]=="1");
                fuel.Restore(int.Parse(fields[1]),int.Parse(fields[2]),pine);
            }
        }

        private static void Trial(string[] inputs, TextWriter file, TextWriter extended, string stand, bool growth, bool living)
        {
            var air = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove = new GroveVolume(air,exchange);
            Plant(inputs, grove.Fuel, stand, growth, living);
            var water = new double[GroveFuel.Count];
            double? first = null;
            for (int t=0; t<4800; t++)
            {
                if (t==2400) Report(file);
                grove.Step(water,.85f,t==40 ? 67 : -1);
                if (first.HasValue) continue;
                for (int i=0; i<GroveFuel.Count; i++)
                    if (i%GroveFuel.Width>7 && grove.Fuel[i]?.Spent>0)
                        first=grove.Tick*TreeFuel.StepSeconds;
            }
            Report(extended);

            void Report(TextWriter output)
            {
                double initial=0,spent=0,far=0;
                int ignited=0;
                for (int i=0; i<GroveFuel.Count; i++)
                {
                    var tree=grove.Fuel[i];
                    if (tree==null) continue;
                    initial+=tree.Initial;
                    spent+=tree.Spent;
                    if (tree.Spent>0) ignited++;
                    if (i%GroveFuel.Width>7) far+=tree.Spent;
                }
                output.WriteLine(FormattableString.Invariant($"{stand},{growth},{living},{initial:F5},{spent:F5},{far:F5},{ignited},{first:F3}"));
                Debug.Log($"PINES {stand} {growth} {living} {ignited}");
            }
        }
    }
}
