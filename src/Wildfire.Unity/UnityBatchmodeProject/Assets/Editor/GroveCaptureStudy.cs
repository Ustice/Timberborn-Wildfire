using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    // Time only a settled capture. This deliberately excludes GPU backlog,
    // the host serializer and the cost of converting bytes to save text.
    public static class GroveCaptureStudy
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var reference=File.ReadAllBytes(Path.Combine(dir,"fire-3200.bin"));
            ComputeShader Load(string name) =>
                AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");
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
