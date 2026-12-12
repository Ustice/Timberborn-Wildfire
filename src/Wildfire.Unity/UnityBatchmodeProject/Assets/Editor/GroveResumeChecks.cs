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
            var settling = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
            if (!settling) throw new InvalidDataException("Missing fallout kernel");
            Check(atmosphere, exchange, true, settling);
        }

        private static void Check(ComputeShader atmosphere, ComputeShader exchange, bool directional,
            ComputeShader settling = null)
        {
            using var original = directional ? GroveVolume.WithWind(atmosphere, exchange) : new GroveVolume(atmosphere, exchange);
            GroveStudy.PlantConnected(original.Fuel);
            if (settling)
            {
                var fractions = new float[GroveFuel.Count];
                for (int i=0; i<fractions.Length; i++) fractions[i]=(i%5)*.25f;
                original.TrackFallout(settling, fractions);
                Array.Clear(fractions, 0, fractions.Length);
            }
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
            using var resumed = GroveVolume.Resume(atmosphere, exchange, saved, settling);
            if (resumed.Directional != directional || (resumed.Fallout != null) != (settling != null)) throw new InvalidDataException("Lost boundary mode");
            void Reject(byte[] data, ComputeShader kernel)
            {
                try
                {
                    using var invalid = GroveVolume.Resume(atmosphere, exchange, data, kernel);
                    throw new Exception("Invalid checkpoint accepted");
                }
                catch (InvalidDataException) {}
            }
            var broken=(byte[])saved.Clone();
            broken[12]=2;
            Reject(broken, settling);
            if (settling)
            {
                Reject(saved, null);
                int ledger = saved.Length - original.Fallout.Columns.count*16;
                int tag = ledger - original.Fallout.Airborne.count*4;
                var columns = new Vector4[original.Fallout.Columns.count];
                original.Fallout.Columns.GetData(columns);
                if (!Array.Exists(columns,c=>c.y>0 && c.y<c.x))
                    throw new Exception("Expected mixed deposits before save");
                foreach (int offset in new[]{tag-4, tag, ledger+4, ledger+12})
                {
                    var corrupt = (byte[])saved.Clone();
                    BitConverter.GetBytes(2e5f).CopyTo(corrupt,offset);
                    Reject(corrupt, settling);
                }
            }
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
            Debug.Log($"RESUME matched {saved.Length} bytes at 88 checkpoints directional={directional} ash={settling!=null}");
        }
    }
}
