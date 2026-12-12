using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static partial class GroveForestStudy
    {
        // Read changes at host boundaries. Ignore native death events when
        // choosing the supply. Exhausted fuel stops taking up water in Core.
        public static void Reservoir()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            if (data.Length!=512 || winds.Length!=800) throw new InvalidDataException("Expected forest inputs");
            WaterTrial(dir,data,winds);
        }

        // Shift the same sequence of pond deliveries through the recorded
        // wind. Keep the length of each forecast and extrapolation identical.
        public static void PondWindows()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var weather=GroveReliefStudy.ReadWinds(dir,0);
            if (data.Length!=512 || weather.Length!=1200) throw new InvalidDataException("Expected forest inputs");
            var folders=PondFolders(dir);
            for (int offset=0;offset<=400;offset+=50)
            {
                var winds=ExtendWind(weather.Skip(offset).Take(800).ToArray());
                foreach (var folder in folders)
                {
                    string key=$"start-{offset*3/5}/{Path.GetFileName(folder)}";
                    string target=Path.Combine(dir,key);
                    Directory.CreateDirectory(target);
                    File.Copy(Path.Combine(folder,"roots.csv"),Path.Combine(target,"roots.csv"));
                    Debug.Log($"POND {key}");
                    WaterTrial(target,data,winds);
                }
            }
        }

        private static Vector2[] ExtendWind(Vector2[] winds) =>
            winds.Concat(Enumerable.Repeat(winds[799],800)).ToArray();

        public static void ReservoirPlans() => BatchWater(false);
        public static void FollowDryPond() => BatchWater(true);
        private static void BatchWater(bool extend)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            if (data.Length!=512 || winds.Length!=800) throw new InvalidDataException("Expected forest inputs");
            // One-bucket controls can still be burning after the last
            // measured wind. Extend only after every root has dried.
            if (extend) winds=ExtendWind(winds);
            foreach (string folder in PondFolders(dir))
            {
                Debug.Log($"POND {Path.GetFileName(folder)}");
                WaterTrial(folder,data,winds);
            }
        }

        private static string[] PondFolders(string dir)
        {
            var folders=Directory.GetDirectories(dir).Where(p=>File.Exists(Path.Combine(p,"roots.csv")))
                .OrderBy(p=>p,StringComparer.Ordinal).ToArray();
            if (folders.Length==0 || folders.Any(p=>File.Exists(Path.Combine(p,"result.csv"))))
                throw new InvalidDataException("Expected fresh pond trials");
            return folders;
        }

        private static void WaterTrial(string dir,Tile[] data,Vector2[] winds)
        {
            using var rows=Results(dir);
            using var trace=new Trace(Path.Combine(dir,"none"));
            // The second half is also a reference for an independent cold restart.
            if (File.Exists(Path.Combine(dir,"checkpoint")))
            {
                if (winds.Length!=1600) throw new InvalidDataException("Expected an extended dry run");
                trace.OnFrame=(grove,_,__)=>
                {
                    if (grove.Tick==3200 || grove.Tick==6400)
                        File.WriteAllBytes(Path.Combine(dir,$"fire-{grove.Tick}.bin"),grove.Capture());
                };
            }
            Trial(Scene.Full,"none",data,winds,rows,trace,rootFolder:dir);
        }

        // Input is an actual disposable game's serialized incident, including
        // its private owner envelope. Only the simulation volume reaches Unity.
        public static void ReplayArchive()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var heights=ReadTiles(dir).Select(t=>t.Height).ToArray();
            var wind=GroveReliefStudy.ReadWinds(dir,350).Last();
            byte[] bytes=File.ReadAllBytes(Path.Combine(dir,"incident.bin"));
            const int prefix=40+512*17;
            var volume=new ArraySegment<byte>(bytes,prefix,bytes.Length-prefix);
            using var grove=GroveVolume.Resume(Load("Atmosphere"),Load("Grove"),volume,Load("GroveFallout"));
            if (grove.Tick!=3400 || !grove.MatchesTerrain(heights,3) ||
                !grove.Capture(bytes.Take(prefix).ToArray()).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("Re-saved archive differs");
            var pines=Enumerable.Range(0,heights.Length).Where(i=>grove.Fuel[i]!=null).ToArray();
            if (pines.Length!=139 || grove.Fuel[142]!=null || !pines.Any(i=>grove.Fuel[i].Rate>0))
                throw new InvalidDataException("Expected active late northern burn");
            var water=new double[heights.Length];
            using var trace=new Trace(Path.Combine(dir,"resumed"));
            while (grove.Tick<6400)
            {
                for (int j=0;j<GroveVolume.Interval;j++) grove.Step(water,wind);
                trace.Write(grove,pines,heights,water);
            }
            Debug.Log($"ARCHIVE matched {bytes.Length} bytes, continued to {grove.Tick}");
        }

        // Run in a new editor process. The dry tail has no more orders,
        // no water and a constant wind. The full final state includes air,
        // tagged fallout, exposure in transit and partially burned trees.
        public static void ResumeDryPond()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var heights=ReadTiles(dir).Select(t=>t.Height).ToArray();
            var wind=GroveReliefStudy.ReadWinds(dir).Last();
            var cases=Directory.GetDirectories(dir).Where(path=>File.Exists(Path.Combine(path,"checkpoint"))).ToArray();
            if (cases.Length==0) throw new InvalidDataException("Missing dry pond checkpoints");
            foreach (string path in cases)
            {
                var saved=File.ReadAllBytes(Path.Combine(path,"fire-3200.bin"));
                using var grove=GroveVolume.Resume(Load("Atmosphere"),Load("Grove"),saved,Load("GroveFallout"));
                if (grove.Tick!=3200 || !grove.MatchesTerrain(heights,3) ||
                    !grove.Capture().AsSpan().SequenceEqual(saved))
                    throw new InvalidDataException("Pond restoration changed state");
                var pines=Enumerable.Range(0,heights.Length).Where(i=>grove.Fuel[i]!=null).ToArray();
                if (pines.Length!=140 || !pines.Any(i=>grove.Fuel[i].Rate>0))
                    throw new InvalidDataException("Expected an active forest fire");
                var water=new double[heights.Length];
                string result=Path.Combine(path,"resumed");
                if (Directory.Exists(result)) throw new InvalidDataException("Already resumed");
                using var trace=new Trace(result);
                while (grove.Tick<6400)
                {
                    for (int i=0;i<GroveVolume.Interval;i++) grove.Step(water,wind);
                    trace.Write(grove,pines,heights,water);
                }
                var expected=File.ReadAllBytes(Path.Combine(path,"fire-6400.bin"));
                if (!grove.Capture().AsSpan().SequenceEqual(expected))
                    throw new InvalidDataException("Dry continuation diverged");
                Debug.Log($"POND restored {Path.GetFileName(path)} {expected.Length} bytes matched");
            }
        }

        private static Queue<(int Step,int Tile,RootSupply Supply)> RootChanges(string dir,int[] owners,int ticks)
        {
            var changes=new Queue<(int Step,int Tile,RootSupply Supply)>();
            int previous=0;
            using var input=File.OpenText(Path.Combine(dir,"roots.csv"));
            bool scaled=input.ReadLine() switch
            {
                "step,tile,alive,moist,soil" => false,
                "step,tile,alive,moist,soil,supply" => true,
                _ => throw new InvalidDataException("Expected pine root observations")
            };
            while (input.ReadLine() is string line)
            {
                var row=line.Split(',');
                if (row.Length!=(scaled ? 6 : 5)) throw new InvalidDataException("Missing root observation");
                int step=int.Parse(row[0]),tile=int.Parse(row[1]);
                if (step<previous || step>=ticks*GroveVolume.Interval || step%GroveVolume.Interval!=0 || !owners.Contains(tile))
                    throw new InvalidDataException("Invalid root history");
                previous=step;
                if (!bool.Parse(row[2])) continue;
                bool moist=bool.Parse(row[3]);
                var supply=scaled ? new RootSupply(float.Parse(row[5],CultureInfo.InvariantCulture))
                    : moist ? RootSupply.Full : default;
                if (moist!=(supply.Fraction>0)) throw new InvalidDataException("Inconsistent root supply");
                changes.Enqueue((step,tile,supply));
            }
            if (!changes.TakeWhile(c=>c.Step==0).Select(c=>c.Tile).SequenceEqual(owners))
                throw new InvalidDataException("Missing initial root states");
            return changes;
        }


        // Each positive depth is a full observation at the start of a host
        // interval. A missing tile is dry, even if wet on the previous tick.
        private static Queue<(int Step,int Tile,float Depth)> ContactHistory(string file,int count,int ticks)
        {
            var contacts=new Queue<(int,int,float)>();
            int lastStep=-1,lastTile=-1;
            using var input=File.OpenText(file);
            if (input.ReadLine()!="step,tile,depth") throw new InvalidDataException("Expected surface water");
            while (input.ReadLine() is string line)
            {
                var row=line.Split(',');
                if (row.Length!=3) throw new InvalidDataException("Incomplete water sample");
                int step=int.Parse(row[0]),tile=int.Parse(row[1]);
                float depth=float.Parse(row[2],CultureInfo.InvariantCulture);
                if (step<0 || step<lastStep || step>=ticks*GroveVolume.Interval || step%GroveVolume.Interval!=0 ||
                    tile<0 || tile>=count || (step==lastStep && tile<=lastTile) || !(depth>0) || !float.IsFinite(depth))
                    throw new InvalidDataException("Invalid surface water history");
                contacts.Enqueue((step,tile,Math.Min(1f,depth)));
                lastStep=step;
                lastTile=tile;
            }
            return contacts;
        }
    }
}
