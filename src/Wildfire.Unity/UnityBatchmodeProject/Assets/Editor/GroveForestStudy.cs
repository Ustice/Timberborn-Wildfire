using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // The ridge's south edge is two tiles from the end of the map.
    // Keep local coordinates stable in the output even when the domain changes.
    public static class GroveForestStudy
    {
        private const int Width=32;
        private readonly struct Tile
        {
            public readonly int Height;
            public readonly float Growth;
            public readonly bool Dead;
            public Tile(string line,int index)
            {
                var f=line.Split(',');
                if (int.Parse(f[0])+8!=index%Width || int.Parse(f[1])+2!=index/Width)
                    throw new InvalidDataException("Unordered forest");
                Height=int.Parse(f[2]);
                Growth=float.Parse(f[3],CultureInfo.InvariantCulture);
                Dead=f[4]=="1";
            }
        }

        private enum Scene { Ridge, Extend, Terrain, Border, Forest, Far, Full }
        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");

        public static void Run() => Study(false);
        public static void Replay() => Study(true);
        // Equal eight-minute windows isolate the effect of weather on the same cut.
        public static void Windows()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            if (data.Length!=512) throw new InvalidDataException("Expected full forest");
            var recording=GroveReliefStudy.ReadWinds(dir,0);
            if (recording.Length!=1200) throw new InvalidDataException("Expected twelve minutes of wind");
            for (int offset=0;offset<=400;offset+=50)
            {
                string folder=Path.Combine(dir,$"start-{offset*3/5}");
                Directory.CreateDirectory(folder);
                var winds=recording.Skip(offset).Take(800).ToArray();
                using var rows=Results(folder);
                foreach (string plan in new[]{"none","east","north"})
                {
                    using var trace=new Trace(Path.Combine(folder,plan));
                    Trial(Scene.Full,plan,data,winds,rows,trace);
                }
            }
        }

        // Everyone starts on the same forecast. Wind and drying continue while
        // the player waits. Allow equal time after every ignition.
        public static void Ignitions()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var weather=GroveReliefStudy.ReadWinds(dir,350);
            if (data.Length!=512 || weather.Length!=850) throw new InvalidDataException("Expected the full forest and forecast");
            foreach (string line in File.ReadLines(Path.Combine(dir,"delays.csv")))
            {
                int wait=int.Parse(line);
                if (wait<0 || wait>50) throw new InvalidDataException("Wait must fit the recorded wind");
                string folder=Path.Combine(dir,$"wait-{wait}");
                if (Directory.Exists(folder)) throw new InvalidDataException("Duplicate ignition");
                Directory.CreateDirectory(folder);
                using var rows=Results(folder);
                var winds=weather.Take(800+wait).ToArray();
                foreach (string plan in new[]{"none","east","north"})
                {
                    using var trace=new Trace(Path.Combine(folder,plan));
                    Trial(Scene.Full,plan,data,winds,rows,trace,ignite:40+wait*GroveVolume.Interval);
                }
            }
        }

        // Complete the two missing controls between Windows/start-240 and
        // Ignitions/wait-50. The spark and all subsequent winds are identical.
        public static void Conditioning()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var weather=GroveReliefStudy.ReadWinds(dir,350);
            if (data.Length!=512 || weather.Length!=850) throw new InvalidDataException("Incomplete forest inputs");
            foreach (var mode in new[]{Condition.AirOnly,Condition.DryingOnly})
            {
                string folder=Path.Combine(dir,mode.ToString());
                Directory.CreateDirectory(folder);
                using var rows=Results(folder);
                bool air=mode==Condition.AirOnly;
                var winds=air ? weather : weather.Skip(50).ToArray();
                foreach (string plan in new[]{"none","east","north"})
                {
                    using var trace=new Trace(Path.Combine(folder,plan));
                    Trial(Scene.Full,plan,data,winds,rows,trace,ignite:air ? 240 : 40,condition:mode);
                }
            }
        }

        private enum Condition { Normal, AirOnly, DryingOnly, Irrigated }

        // Replay the fully irrigated stand and dry control at the same spark.
        // Earlier deaths in the control must not shut off the other run's roots.
        public static void Irrigation()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            if (data.Length!=512 || winds.Length!=800) throw new InvalidDataException("Expected forest inputs");
            var plants=File.ReadLines(Path.Combine(dir,"roots.csv")).Skip(1)
                .Select(line=>line.Split(',')).TakeWhile(row=>row[0]=="0").ToArray();
            var living=Enumerable.Range(0,512).Where(i=>i%32>0 && i%32<31 && i/32>0 && i/32<15 &&
                data[i].Growth>0 && !data[i].Dead).ToArray();
            if (living.Length!=120 || !plants.Select(row=>int.Parse(row[1])).SequenceEqual(living) ||
                plants.Any(row=>row.Length!=5 || row.Skip(2).Any(flag=>flag!="True")))
                throw new InvalidDataException("Expected 120 irrigated living pines at the start");
            foreach (var mode in new[]{Condition.Irrigated,Condition.Normal})
            {
                string folder=Path.Combine(dir,mode.ToString());
                Directory.CreateDirectory(folder);
                using var rows=Results(folder);
                foreach (string plan in new[]{"none","north","east"})
                {
                    using var trace=new Trace(Path.Combine(folder,plan));
                    Trial(Scene.Full,plan,data,winds,rows,trace,condition:mode);
                }
            }
        }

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

        // Repeat the same wind and ignition with different native delivery
        // histories. A single editor keeps setup out of each comparison.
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

        private static Queue<(int Step,int Tile,RootSupply Supply)> RootChanges(string dir,int[] owners)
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
                if (step<previous || step>=3200 || step%GroveVolume.Interval!=0 || !owners.Contains(tile))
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

        internal static void ReplayCards(Action<GroveVolume,int[],int[]> capture)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            using var rows=Results(dir);
            using var trace=new Trace(Path.Combine(dir,"none")) { OnFrame=capture };
            Trial(Scene.Full,"none",ReadTiles(dir),GroveReliefStudy.ReadWinds(dir),rows,trace);
        }

        public static void FollowBurn()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var weather=GroveReliefStudy.ReadWinds(dir,350);
            if (data.Length!=512 || weather.Length!=850) throw new InvalidDataException("Incomplete forest inputs");
            // No further measured weather. Hold the last vector to compare
            // continuation with uninterrupted play under the same forcing.
            var winds=weather.Concat(Enumerable.Repeat(weather[849],750)).ToArray();
            using var rows=Results(dir);
            using var trace=new Trace(Path.Combine(dir,"north"));
            Trial(Scene.Full,"north",data,winds,rows,trace,ignite:240);
        }

        public static void Pickup()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            using var rows=Results(dir);
            foreach (string line in File.ReadLines(Path.Combine(dir,"pickup.csv")))
            {
                int tick=int.Parse(line);
                if (tick<1 || tick>142) throw new InvalidDataException("Expected a collection through first fuel loss");
                string name="pickup-"+tick;
                using var trace=new Trace(Path.Combine(dir,name));
                Trial(Scene.Full,name,data,winds,rows,trace,tick);
            }
        }

        private static Tile[] ReadTiles(string dir) =>
            File.ReadLines(Path.Combine(dir,"forest.csv")).Skip(1).Select((r,i)=>new Tile(r,i)).ToArray();

        private static StreamWriter Results(string dir)
        {
            var rows=File.CreateText(Path.Combine(dir,"result.csv"));
            rows.WriteLine("scene,plan,x,y,height,dead,initial,first,last,spent,exhausted,ash,tagged");
            return rows;
        }

        private static void Study(bool replay)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var data=ReadTiles(dir);
            var winds=GroveReliefStudy.ReadWinds(dir);
            if (data.Length!=512 || winds.Length!=800) throw new InvalidDataException("Expected ridge weather and forest");
            using var rows=Results(dir);
            foreach (Scene scene in Enum.GetValues(typeof(Scene)))
            {
                if (replay && scene!=Scene.Full) continue;
                foreach (string plan in new[]{"none","east","north","upper"})
                {
                    using var trace=replay ? new Trace(Path.Combine(dir,plan)) : null;
                    Trial(scene,plan,data,winds,rows,trace);
                }
            }
        }

        private static bool Original(int x,int y) => x>0 && x<15 && y>0 && y<7;

        private static void Trial(Scene scene,string plan,Tile[] data,Vector2[] winds,StreamWriter rows,Trace trace,int pickup=-1,int ignite=40,Condition condition=Condition.Normal,string rootFolder=null)
        {
            var size=scene==Scene.Ridge ? GroveExtent.Standard :
                scene>=Scene.Far ? new GroveExtent(32,16) : new GroveExtent(24,12);
            int dx=(size.Columns-16)/2,dy=scene==Scene.Ridge ? 0 : 2;
            int X(int i)=>i%size.Columns-dx;
            int Y(int i)=>i/size.Columns-dy;
            int Index(int x,int y)=>x+dx+(y+dy)*size.Columns;
            Tile At(int x,int y)=>data[x+8+Width*(y+2)];
            int Floor(int x,int y)=>scene==Scene.Extend
                ? At(Math.Clamp(x,0,15),Math.Clamp(y,0,7)).Height : At(x,y).Height;
            bool Include(int x,int y)
            {
                if (scene==Scene.Border) return x>=0 && x<16 && y>=0 && y<8;
                if (scene==Scene.Forest || scene==Scene.Far) return x>-4 && x<19 && y>-2 && y<9;
                if (scene==Scene.Full) return x>-8 && x<23 && y>-2 && y<13;
                return Original(x,y);
            }

            var tiles=Enumerable.Range(0,size.Count).ToArray();
            var heights=tiles.Select(i=>Floor(X(i),Y(i))).ToArray();
            using var grove=GroveVolume.WithTerrain(Load("Atmosphere"),Load("Grove"),size,heights,3);
            foreach (int i in tiles)
            {
                int x=X(i),y=Y(i);
                var tile=At(x,y);
                if (!Include(x,y) || tile.Growth==0) continue;
                grove.Fuel.Restore(x+dx,y+dy,TreeFuel.InitialPine(tile.Growth,tile.Dead));
            }
            if (plan=="east") grove.Fuel.ClearBeforeStart(Index(7,1));
            if (plan=="north") grove.Fuel.ClearBeforeStart(Index(6,2));
            int spark=Index(plan=="upper" ? 5 : 6,1);
            var pines=tiles.Where(i=>grove.Fuel[i]!=null).ToArray();
            var sources=new float[size.Count];
            sources[spark]=1;
            var ash=grove.TrackFallout(Load("GroveFallout"),sources);
            var water=new double[size.Count];
            var roots=Array.Empty<RootSupply>();
            if (condition==Condition.Irrigated)
            {
                roots=new RootSupply[size.Count];
                foreach (int i in pines) if (!At(X(i),Y(i)).Dead) roots[i]=RootSupply.Full;
            }
            Queue<(int Step,int Tile,RootSupply Supply)> changes=null;
            if (rootFolder!=null)
            {
                roots=new RootSupply[size.Count];
                changes=RootChanges(rootFolder,pines.Where(i=>!At(X(i),Y(i)).Dead).ToArray());
                if (winds.Length>800 && changes.GroupBy(c=>c.Tile).Any(group=>group.Last().Supply.Fraction>0))
                    throw new InvalidDataException("Cannot extend a wet pond without further soil observations");
            }
            if (condition==Condition.DryingOnly)
            {
                foreach (int i in pines)
                    for (int t=0;t<200;t++) grove.Fuel[i].Step(0);
            }
            if (condition==Condition.AirOnly)
            {
                // Exact equilibrium for a cool, living pine at 0.4 moisture.
                // Keep dead wood dry. Remove all contact before the normal run.
                foreach (int i in pines)
                    if (!At(X(i),Y(i)).Dead) water[i]=.012;
            }
            var first=new int[size.Count];
            var last=new int[size.Count];
            var watch=System.Diagnostics.Stopwatch.StartNew();
            foreach (var wind in winds)
            {
                while (changes!=null && changes.Count>0 && changes.Peek().Step==grove.Tick)
                {
                    var change=changes.Dequeue();
                    roots[change.Tile]=change.Supply;
                }
                if (condition==Condition.AirOnly && grove.Tick==200)
                {
                    foreach (int i in pines)
                    {
                        var tree=grove.Fuel[i];
                        if (tree.Moisture!=(At(X(i),Y(i)).Dead ? 0 : .4) || tree.Heat!=0 || tree.Spent!=0)
                            throw new InvalidDataException("Fuel changed while conditioning air");
                    }
                    Array.Clear(water,0,water.Length);
                }
                if (grove.Tick==pickup*GroveVolume.Interval)
                {
                    int target=Index(7,1);
                    var tree=grove.Fuel[target];
                    Debug.Log($"FOREST pickup {pickup} heat {tree.Heat:R} spent {tree.Spent:R} dose {grove.Transfer(target):R}");
                    if (tree.Damage==PineDamage.Intact)
                    {
                        grove.HarvestUnburned(target);
                        if (grove.Transfer(target)!=0) throw new InvalidDataException("Stale heat packet");
                        pines=pines.Where(i=>i!=target).ToArray();
                    }
                }
                for (int step=0;step<GroveVolume.Interval;step++)
                {
                    grove.Step(water,wind,grove.Tick==ignite ? spark : -1,roots);
                    foreach (int i in pines)
                    {
                        if (grove.Fuel[i].Rate<=0) continue;
                        if (first[i]==0) first[i]=grove.Tick;
                        last[i]=grove.Tick;
                    }
                }
                trace?.Write(grove,pines,heights,water);
            }
            watch.Stop();
            var columns=Balance(grove,pines.Sum(i=>grove.Fuel[i].Spent),grove.Fuel[spark].Spent);
            foreach (int i in tiles)
            {
                var tree=grove.Fuel[i];
                var (mass,tagged)=GroveFallout.Deposit(columns,i,size);
                int x=X(i),y=Y(i);
                bool dead=tree!=null && At(x,y).Dead;
                rows.WriteLine(FormattableString.Invariant($"{scene},{plan},{x},{y},{heights[i]},{dead},{tree?.Initial ?? 0:R},{first[i]},{last[i]},{tree?.Spent ?? 0:R},{tree?.Damage==PineDamage.Exhausted},{mass:R},{tagged:R}"));
            }
            rows.Flush();
            var lost=pines.Where(i=>grove.Fuel[i].Damage==PineDamage.Exhausted).ToArray();
            int core=lost.Count(i=>Original(X(i),Y(i)));
            int live=lost.Count(i=>!At(X(i),Y(i)).Dead);
            int active=pines.Count(i=>grove.Fuel[i].Rate>0);
            Debug.Log($"FOREST {scene} {plan} trees {pines.Length} exhausted {lost.Length} core {core} killed {live} active {active} ms {watch.Elapsed.TotalMilliseconds:F1} air {grove.AirBufferBytes}");
        }

        private sealed class Trace : IDisposable
        {
            internal Action<GroveVolume,int[],int[]> OnFrame;
            private readonly StreamWriter trees,ground;
            private readonly Vector4[] columns=new Vector4[32*16*16];

            internal Trace(string path)
            {
                Directory.CreateDirectory(path);
                trees=File.CreateText(Path.Combine(path,"trees.csv"));
                ground=File.CreateText(Path.Combine(path,"deposits.csv"));
                trees.WriteLine("step,tile,water,heat,moisture,rate,spent,next_dose");
                ground.WriteLine("tick,x,y,ash,tagged");
            }

            internal void Write(GroveVolume grove,int[] pines,int[] heights,double[] water)
            {
                foreach (int i in pines)
                {
                    var tree=grove.Fuel[i];
                    trees.WriteLine(FormattableString.Invariant($"{grove.Tick},{i},{water[i]:R},{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R},{tree.Spent:R},{grove.Transfer(i):R}"));
                }
                OnFrame?.Invoke(grove,pines,heights);
                int tick=grove.Tick/GroveVolume.Interval;
                if (tick%50!=0) return;
                grove.Fallout.Columns.GetData(columns);
                for (int i=0;i<heights.Length;i++)
                {
                    var (mass,part)=GroveFallout.Deposit(columns,i,grove.Extent);
                    if (heights[i]==0) mass=part=0;
                    ground.WriteLine(FormattableString.Invariant($"{tick},{i%Width},{i/Width},{mass:R},{part:R}"));
                }
            }

            public void Dispose()
            {
                trees.Dispose();
                ground.Dispose();
            }
        }

        private static Vector4[] Balance(GroveVolume grove,double emitted,double tagged)
        {
            var air=new Vector2[grove.Gas.count];
            var tags=new float[air.Length];
            var columns=new Vector4[grove.Fallout.Columns.count];
            grove.Gas.GetData(air);
            grove.Fallout.ReadTags(tags);
            grove.Fallout.Columns.GetData(columns);
            static void Check(double total,double part)
            {
                if (!(total>=0 && part>=0 && part<=total+.00001))
                    throw new InvalidDataException("Invalid tagged fraction");
            }
            for (int i=0;i<air.Length;i++) Check(air[i].x,tags[i]);
            foreach (var c in columns)
            {
                Check(c.x,c.y);
                Check(c.z,c.w);
            }
            double mass=air.Sum(v=>(double)v.x)/64+columns.Sum(c=>(double)c.x+c.z);
            double trace=tags.Sum(t=>(double)t)/64+columns.Sum(c=>(double)c.y+c.w);
            if (Math.Abs(mass-emitted)>.001 || Math.Abs(trace-tagged)>.001)
                throw new InvalidDataException($"Lost smoke {mass-emitted} or tracer {trace-tagged}");
            return columns;
        }
    }
}
