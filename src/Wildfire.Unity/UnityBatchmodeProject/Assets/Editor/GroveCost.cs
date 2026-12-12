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
    public static class GroveCost
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var pulse=File.ReadLines(Path.Combine(dir,"living.csv"))
                .Where(s=>s.StartsWith("channel,")).Skip(40)
                .Select(row=>double.Parse(row.Split(',')[2],CultureInfo.InvariantCulture)).ToArray();
            if (pulse.Length!=160) throw new InvalidDataException("Expected 160 water samples");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var reference=GroveVolume.Reference(air,exchange);
            using var open=new GroveVolume(air,exchange);
            GrovePineStudy.Plant(inputs,reference.Fuel,"patch",true,true);
            GrovePineStudy.Plant(inputs,open.Fuel,"patch",true,true);
            Debug.Log($"GROVE COST air buffers {reference.AirBufferBytes} to {open.AirBufferBytes}");
            if (reference.AirBufferBytes-open.AirBufferBytes!=open.Gas.count*20L)
                throw new InvalidDataException("Unexpected open grove buffer footprint");
            var water=new double[GroveFuel.Count];
            using var output=File.CreateText(Path.Combine(dir,"perf.csv"));
            output.WriteLine("tick,first,reference_ms,open_ms");
            for (int trial=0;trial<200;trial++)
            {
                int index=trial-25;
                for (int i=7;i<water.Length;i+=GroveFuel.Width)
                    water[i]=index>=0 && index<pulse.Length ? pulse[index] : 0;
                bool refFirst=trial%2==0;
                double a=TimeBurst(refFirst ? reference : open);
                double b=TimeBurst(refFirst ? open : reference);
                if (!reference.Capture().AsSpan().SequenceEqual(open.Capture()))
                    throw new InvalidDataException($"Grove mismatch at step {open.Tick}");
                output.WriteLine(FormattableString.Invariant($"{open.Tick},{(refFirst?"reference":"open")},{(refFirst?a:b):F4},{(refFirst?b:a):F4}"));
            }
            double spent=Enumerable.Range(0,GroveFuel.Count).Sum(i=>open.Fuel[i]?.Spent ?? 0);
            if (Math.Abs(spent-507.914815)>.001) throw new InvalidDataException($"Unexpected pulse result {spent}");
            Debug.Log($"GROVE COST 200 byte matches, spent {spent:F6}");

            double TimeBurst(GroveVolume grove)
            {
                var timer=Stopwatch.StartNew();
                for (int j=0;j<24;j++) grove.Step(water,.85f,grove.Tick==40 ? 67 : -1);
                return timer.Elapsed.TotalMilliseconds;
            }
        }
    }
}
