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
            CheckTagLifetime(atmosphere, exchange, settling);
            Check(atmosphere, exchange, true, null, true);
            Check(atmosphere, exchange, true, settling, true);
            Check(atmosphere, exchange, true, null, true, new GroveExtent(16,12));
            Check(atmosphere, exchange, true, settling, true, new GroveExtent(24,12));
        }

        // The clean path may skip a buffer only while there is no tag in flight.
        private static void CheckTagLifetime(ComputeShader air, ComputeShader exchange, ComputeShader settle)
        {
            var clear = new float[GroveFuel.Count];
            var marked = new float[GroveFuel.Count];
            marked[67] = .75f;
            var water = new double[GroveFuel.Count];
            using var eager = GroveVolume.WithWind(air, exchange);
            using var lazy = GroveVolume.WithWind(air, exchange);
            GroveStudy.PlantConnected(eager.Fuel);
            GroveStudy.PlantConnected(lazy.Fuel);
            eager.TrackFallout(settle, marked).UpdateSources(clear);
            lazy.TrackFallout(settle, clear);
            if (!eager.Fallout.TracksTags || lazy.Fallout.TracksTags)
                throw new InvalidDataException("Unexpected initial tag allocation");

            void Compare(GroveVolume other, int stop)
            {
                while (other.Tick < stop)
                {
                    var wind = new Vector2(.16f, -.27f);
                    int seed = eager.Tick == 40 ? 67 : -1;
                    eager.Step(water, wind, seed);
                    other.Step(water, wind, seed);
                    if (eager.Tick % 4 != 0) continue;
                    var a=eager.Capture();
                    var b=other.Capture();
                    if (a.AsSpan().SequenceEqual(b)) continue;
                    int first=0;
                    while (a[first]==b[first]) first++;
                    int idx=first/4*4;
                    throw new InvalidDataException($"Tag lifetime mismatch at {other.Tick} byte {first}/{a.Length} ledger {a.Length-32768} {BitConverter.ToSingle(a,idx):R}/{BitConverter.ToSingle(b,idx):R}");
                }
            }

            Compare(lazy, 120);
            using var fresh = GroveVolume.Resume(air, exchange, lazy.Capture(), settle);
            if (fresh.Fallout.TracksTags) throw new Exception("Clean save allocated tracers");
            Compare(fresh, 160);
            fresh.Fallout.UpdateSources(marked);
            eager.Fallout.UpdateSources(marked);
            Compare(fresh, 240);
            fresh.Fallout.UpdateSources(clear);
            eager.Fallout.UpdateSources(clear);
            Compare(fresh, 256);
            using var plume = GroveVolume.Resume(air, exchange, fresh.Capture(), settle);
            if (!plume.Fallout.TracksTags) throw new Exception("Lost airborne tags after source cleared");
            Compare(plume, 640);
            Debug.Log("RESUME matched all 160 tag transitions and two reloads");
        }

        private static void Check(ComputeShader atmosphere, ComputeShader exchange, bool directional,
            ComputeShader settling = null, bool terrain = false, GroveExtent forest = null)
        {
            var size=forest ?? GroveExtent.Standard;
            var heights=new int[size.Count];
            for (int i=0;i<heights.Length;i++) heights[i]=2+(i/7)%3;
            using var original = terrain ? GroveVolume.WithTerrain(atmosphere,exchange,size,heights,3) :
                directional ? GroveVolume.WithWind(atmosphere, exchange) : new GroveVolume(atmosphere, exchange);
            Array.Clear(heights,0,heights.Length);
            GroveStudy.PlantConnected(original.Fuel);
            int ignition=3+4*size.Columns;
            if (forest!=null)
            {
                original.Fuel.Plant(size.Columns-3,9);
                original.Fuel.Plant(1,10);
                ignition=size.Columns-3+9*size.Columns;
            }
            if (settling)
            {
                var fractions = new float[size.Count];
                for (int i=0; i<fractions.Length; i++) fractions[i]=(i%5)*.25f;
                if (forest!=null) fractions[ignition]=.5f;
                original.TrackFallout(settling, fractions);
                Array.Clear(fractions, 0, fractions.Length);
            }
            var water = new double[size.Count];
            void Advance(GroveVolume grove)
            {
                Vector2 wind = !directional ? new Vector2(.85f,0) :
                    grove.Tick < 420 ? new Vector2(-.22f,.18f) : new Vector2(.31f,-.5f);
                int spark=grove.Tick==40 ? ignition : -1;
                if (grove==original) grove.Step(water,wind,spark);
                else grove.QueueStep(water,wind,spark);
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
            int header=forest==null ? 8 : 12;
            if (forest!=null)
            {
                if (resumed.Extent.Columns!=size.Columns || resumed.Extent.Rows!=size.Rows ||
                    !(resumed.Fuel[ignition].Spent>0)) throw new Exception("Lost forest fuel");
                try { resumed.Fuel.ClearBeforeStart(1+10*size.Columns); throw new Exception("Cleared after resume"); }
                catch (InvalidOperationException) {}
                foreach (int offset in new[]{8,9,10,11})
                {
                    broken[offset]=255;
                    Reject(broken,settling);
                    saved.CopyTo(broken,0);
                }
            }
            if (terrain)
            {
                // A save owns its heights even if the caller reuses its input array.
                if (saved[header]!=3 || saved[header+1]!=2) throw new Exception("Wrong floor metadata");
                foreach (int offset in new[]{header,header+1,header+size.Count})
                {
                    broken[offset]=10;
                    Reject(broken,settling);
                    saved.CopyTo(broken,0);
                }
            }
            broken[header+4+(terrain ? 1+size.Count : 0)]=2;
            Reject(broken, settling);
            if (settling)
            {
                Reject(saved, null);
                int ledger = saved.Length - original.Fallout.Columns.count*16;
                int tag = ledger - original.Fallout.AirCellCount*4;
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
                if (original.Tick%16==4 && original.Transfer(ignition)!=resumed.Transfer(ignition))
                    throw new InvalidDataException($"Deferred exchange mismatch at {original.Tick}");
                if (original.Tick % 24 == 0 &&
                    !original.Capture().AsSpan().SequenceEqual(resumed.Capture()))
                    throw new InvalidDataException($"Grove mismatch at {original.Tick}");
                if (original.Tick == 2400) break;
                if (original.Tick == 312 || original.Tick == 792)
                    for (int i = 7; i < water.Length; i += size.Columns)
                        water[i] = original.Tick == 312 ? 1 : 0;
                Advance(original);
                Advance(resumed);
            }
            Debug.Log($"RESUME matched {saved.Length} bytes at 88 checkpoints directional={directional} ash={settling!=null} terrain={terrain} dimensions={size.Columns}x{size.Rows}");
        }
    }
}
