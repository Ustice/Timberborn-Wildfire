using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    // Measure capture and reload separately. Both deliberately exclude the
    // host serializer, the cost of converting to save text and disk I/O.
    public static class GroveCaptureStudy
    {
        public static void LoadSeries()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var reference=File.ReadAllBytes(Path.Combine(dir,"fire-3200.bin"));
            var atmosphere=Load("Atmosphere");
            var transfer=Load("Grove");
            var settling=Load("GroveFallout");
            var barrier=new Vector2[1];
            using var rows=new StreamWriter(new FileStream(Path.Combine(dir,"measure.csv"),FileMode.CreateNew));
            rows.WriteLine("sample,bytes,ms");
            var timer=new Stopwatch();
            for (int i=-3;i<25;i++)
            {
                timer.Restart();
                using var grove=GroveVolume.Resume(atmosphere,transfer,reference,settling);
                grove.Gas.GetData(barrier,0,0,1);
                timer.Stop();
                if (grove.Tick!=3200 || !grove.Capture().AsSpan().SequenceEqual(reference))
                    throw new InvalidDataException("Reload differs from the source snapshot");
                if (i>=0) rows.WriteLine(FormattableString.Invariant($"{i},{reference.Length},{timer.Elapsed.TotalMilliseconds:F5}"));
            }
            Debug.Log($"CAPTURE verified 25 reloads of {reference.Length} bytes");
        }

        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");

        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var reference=File.ReadAllBytes(Path.Combine(dir,"fire-3200.bin"));
            using var grove=GroveVolume.Resume(Load("Atmosphere"),Load("Grove"),reference,Load("GroveFallout"));
            if (grove.Tick!=3200 || grove.Extent.Count!=512 || grove.Fallout==null)
                throw new InvalidDataException("Expected an active eight-minute forest checkpoint");
            var prefix=new byte[40+512*17];
            new System.Random(72).NextBytes(prefix);
            using var rows=new StreamWriter(new FileStream(Path.Combine(dir,"measure.csv"),FileMode.CreateNew));
            rows.WriteLine("sample,bytes,ms");
            var timer=new Stopwatch();
            for (int i=-3;i<25;i++)
            {
                timer.Restart();
                var actual=grove.Capture(prefix);
                timer.Stop();
                if (!actual.AsSpan(0,prefix.Length).SequenceEqual(prefix) ||
                    !actual.AsSpan(prefix.Length).SequenceEqual(reference))
                    throw new InvalidDataException("Forest capture differs from saved bytes");
                if (i<0) continue;
                rows.WriteLine(FormattableString.Invariant($"{i},{actual.Length},{timer.Elapsed.TotalMilliseconds:F5}"));
            }
            // Unity Mono returns zero from GetAllocatedBytesForCurrentThread.
            // Write the actual element counts and strides for an independent
            // calculation of temporary readback array payloads.
            Debug.Log($"CAPTURE gas {grove.Gas.count} {grove.Gas.stride} tags {grove.Fallout.AirCellCount} columns {grove.Fallout.Columns.count} {grove.Fallout.Columns.stride}");
            Debug.Log($"CAPTURE verified 25 snapshots of {reference.Length} bytes + {prefix.Length} prefix");
        }
    }
}
