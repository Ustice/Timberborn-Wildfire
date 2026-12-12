using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveResumeChecks
    {
        public static void Run()
        {
            var atmosphere = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var original = new GroveVolume(atmosphere, exchange);
            GroveStudy.PlantConnected(original.Fuel);
            var water = new double[GroveFuel.Count];
            void Advance(GroveVolume grove) => grove.Step(water, .85f, grove.Tick == 40 ? 67 : -1);
            Advance(original);
            try { original.Capture(); throw new Exception("Partial exchange accepted"); }
            catch (InvalidOperationException) {}
            while (original.Tick < 312) Advance(original);
            var saved = original.Capture();
            using var resumed = GroveVolume.Resume(atmosphere, exchange, saved);
            for (;;)
            {
                if (original.Tick % 24 == 0 &&
                    !original.Capture().AsSpan().SequenceEqual(resumed.Capture()))
                    {
                    var a = original.Capture();
                    var b = resumed.Capture();
                    int i = 0;
                    while(i<a.Length && a[i]==b[i]) i++;
                    throw new InvalidDataException($"Mismatch at {original.Tick}, byte {i} of {a.Length} vs {b.Length}");
                }
                if (original.Tick == 2400) break;
                if (original.Tick == 312 || original.Tick == 792)
                    for (int i = 7; i < water.Length; i += 16)
                        water[i] = original.Tick == 312 ? 1 : 0;
                Advance(original);
                Advance(resumed);
            }
            Debug.Log($"RESUME matched {saved.Length} bytes at 88 checkpoints");
        }
    }
}
