using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    // Compare both pressure stencils on the same GPU. Only the timed blocks
    // include readback of the usual tree transfers. Checkpoints are separate.
    public static class GrovePressure
    {
        public static void Run() => Benchmark(false);
        public static void Terrain() => Benchmark(true);

        private static void Benchmark(bool terrain)
        {
            string path=AssetDatabase.GenerateUniqueAssetPath("Assets/Editor/ReferencePressure.compute");
            try
            {
                string source=File.ReadAllText("Assets/Atmosphere.compute");
                if (!source.Contains("!defined(REFERENCE_PRESSURE)"))
                    throw new InvalidDataException("Missing general pressure switch");
                File.WriteAllText(path,"#define REFERENCE_PRESSURE 1\n"+source);
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                Compare(AssetDatabase.LoadAssetAtPath<ComputeShader>(path),terrain);
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        private static void Compare(ComputeShader baseline,bool terrain)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var winds=terrain ? GroveReliefStudy.ReadWinds(dir) : File.ReadLines(Path.Combine(dir,"wind.csv")).Skip(401)
                .Select(row=>row.Split(',')).Select(r=>new Vector2(
                    float.Parse(r[4],CultureInfo.InvariantCulture),
                    float.Parse(r[5],CultureInfo.InvariantCulture))).ToArray();
            if (winds.Length!=800) throw new InvalidDataException("Expected eight minutes of wind");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var heights=terrain ? GroveReliefStudy.ReadTerrain(dir) : null;
            GroveVolume Open(ComputeShader source) => terrain ?
                GroveVolume.WithTerrain(source,exchange,heights,3) : GroveVolume.WithWind(source,exchange);
            using var reference=Open(baseline);
            using var fast=Open(air);
            if (terrain)
            {
                var ash=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
                var sources=new float[GroveFuel.Count];
                sources[101]=1;
                reference.TrackFallout(ash,sources);
                fast.TrackFallout(ash,sources);
            }
            GrovePineStudy.Plant(inputs,reference.Fuel,"patch",true,true);
            GrovePineStudy.Plant(inputs,fast.Fuel,"patch",true,true);
            var water=new double[GroveFuel.Count];
            using var output=File.CreateText(Path.Combine(dir,"pressure.csv"));
            output.WriteLine("tick,first,reference_ms,fast_ms");
            for (int trial=0;trial<200;trial++)
            {
                bool refFirst=trial%2==0;
                double a=TimeBurst(refFirst ? reference : fast);
                double b=TimeBurst(refFirst ? fast : reference);
                if (!reference.Capture().AsSpan().SequenceEqual(fast.Capture()))
                    throw new InvalidDataException($"Pressure mismatch at step {fast.Tick}");
                output.WriteLine(FormattableString.Invariant($"{fast.Tick},{(refFirst?"reference":"fast")},{(refFirst?a:b):F4},{(refFirst?b:a):F4}"));
            }
            double spent=Enumerable.Range(0,GroveFuel.Count).Sum(i=>fast.Fuel[i]?.Spent ?? 0);
            if (Math.Abs(spent-(terrain ? 296.820297 : 296.906812))>.001) throw new InvalidDataException("Unexpected dry grove result");
            Debug.Log($"PRESSURE 200 byte matches, spent {spent:F6}");

            double TimeBurst(GroveVolume grove)
            {
                var timer=Stopwatch.StartNew();
                for (int j=0;j<16;j++)
                    grove.Step(water,winds[grove.Tick/GroveVolume.Interval],grove.Tick==40 ? 101 : -1);
                return timer.Elapsed.TotalMilliseconds;
            }
        }
    }
}
