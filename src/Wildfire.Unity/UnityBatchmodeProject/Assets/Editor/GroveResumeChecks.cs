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
            Check(atmosphere, exchange, false);
            Check(atmosphere, exchange, true);
        }

        private static void Check(ComputeShader atmosphere, ComputeShader exchange, bool directional)
        {
            using var original = directional ? GroveVolume.WithWind(atmosphere, exchange) : new GroveVolume(atmosphere, exchange);
            GroveStudy.PlantConnected(original.Fuel);
            var water = new double[GroveFuel.Count];
            void Advance(GroveVolume grove)
            {
                Vector2 wind = !directional ? new Vector2(.85f,0) :
                    grove.Tick < 420 ? new Vector2(-.22f,.18f) : new Vector2(.31f,-.5f);
                grove.Step(water,wind,grove.Tick == 40 ? 67 : -1);
            }
            Advance(original);
            try { original.Capture(); throw new Exception("Partial exchange accepted"); }
            catch (InvalidOperationException) {}
            while (original.Tick < 312) Advance(original);
            var saved = Convert.FromBase64String(Convert.ToBase64String(original.Capture()));
            using var resumed = GroveVolume.Resume(atmosphere, exchange, saved);
            if (resumed.Directional != directional) throw new InvalidDataException("Lost boundary mode");
            var broken=(byte[])saved.Clone();
            broken[12]=2;
            try
            {
                using var invalid = GroveVolume.Resume(atmosphere, exchange, broken);
                throw new Exception("Corrupt tree flag accepted");
            }
            catch (InvalidDataException) {}
            for (;;)
            {
                if (original.Tick % 24 == 0 &&
                    !original.Capture().AsSpan().SequenceEqual(resumed.Capture()))
                    throw new InvalidDataException($"Grove mismatch at {original.Tick}");
                if (original.Tick == 2400) break;
                if (original.Tick == 312 || original.Tick == 792)
                    for (int i = 7; i < water.Length; i += 16)
                        water[i] = original.Tick == 312 ? 1 : 0;
                Advance(original);
                Advance(resumed);
            }
            Debug.Log($"RESUME matched {saved.Length} bytes at 88 checkpoints directional={directional}");
        }
    }
}
