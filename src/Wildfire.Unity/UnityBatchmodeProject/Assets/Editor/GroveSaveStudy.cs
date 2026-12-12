using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    // Load the same live solver state once. Do not time the file, comparison,
    // host archive or first-use shader setup. Keep the GPU idle between samples.
    public static class GroveSaveStudy
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var bytes=File.ReadAllBytes(Path.Combine(dir,"checkpoint.bin"));
            ComputeShader Load(string name) => AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");
            using var grove=GroveVolume.Resume(Load("Atmosphere"),Load("Grove"),bytes,Load("GroveFallout"));
            if (grove.Tick!=1408 || grove.Extent.Count!=512 || grove.Fallout==null)
                throw new InvalidDataException("Expected the live forest checkpoint");

            using var rows=File.CreateText(Path.Combine(dir,"saves.csv"));
            rows.WriteLine("sample,bytes,ms");
            var clock=new Stopwatch();
            for (int sample=-3;sample<21;sample++)
            {
                clock.Restart();
                byte[] copy=grove.Capture();
                clock.Stop();
                if (!copy.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Checkpoint changed after loading");
                rows.WriteLine(FormattableString.Invariant($"{sample},{bytes.Length},{clock.Elapsed.TotalMilliseconds:R}"));
            }
            var header=new byte[]{1,4,9,16,25,36,49};
            var wrapped=grove.Capture(header);
            if (!wrapped.AsSpan(0,header.Length).SequenceEqual(header) ||
                !wrapped.AsSpan(header.Length).SequenceEqual(bytes))
                throw new InvalidDataException("Bad prefix or altered solver bytes");
            var segment=new ArraySegment<byte>(wrapped,header.Length,bytes.Length);
            using var loaded=GroveVolume.Resume(Load("Atmosphere"),Load("Grove"),segment,Load("GroveFallout"));
            if (!loaded.Capture().AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("Embedded solver changed after loading");
            Debug.Log($"FOREST saved 24 exact copies at {grove.Tick} and loaded an embedded packet");
        }
    }
}
