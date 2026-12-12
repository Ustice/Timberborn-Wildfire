using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Same 59 trunks and spark. Compare a flat domain with the native height
    // field without simultaneously introducing neighboring fuel.
    public static class GroveReliefStudy
    {
        private const int N=GroveVolume.Scale;
        private const int W=GroveFuel.Width*N, D=GroveFuel.Depth*N;
        private const int Seed=101;
        internal static int[] ReadTerrain(string dir) =>
            File.ReadLines(Path.Combine(dir,"relief.csv")).Skip(1).Select((line,i)=>
            {
                var row=line.Split(',');
                if (int.Parse(row[0])+16*int.Parse(row[1])!=i) throw new InvalidDataException("Wrong relief order");
                int h=int.Parse(row[2]);
                if (row[4]=="1" && h!=3) throw new InvalidDataException("Original pine moved");
                return h;
            }).ToArray();

        internal static Vector2[] ReadWinds(string dir,int offset=400) =>
            File.ReadLines(Path.Combine(dir,"wind.csv")).Skip(1+offset).Select(line=>
            {
                var row=line.Split(',');
                float Read(int i)=>float.Parse(row[i],CultureInfo.InvariantCulture);
                return new Vector2(Read(1),-Read(2))*Read(3);
            }).ToArray();

        public static void Run()
        {
            var dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var stand=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var terrain=ReadTerrain(dir);
            var winds=ReadWinds(dir);
            if (terrain.Length!=128 || winds.Length!=800) throw new InvalidDataException("Wrong relief inputs");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var shader=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
            using var history=File.CreateText(Path.Combine(dir,"heights.csv"));
            using var map=File.CreateText(Path.Combine(dir,"landings.csv"));
            history.WriteLine("case,tick,spent,dead,flames,air,ground,pit,escaped,tracerError");
            map.WriteLine("case,tick,x,y,deposit,tagged");
            var atZero=new int[128];
            var raised=Enumerable.Repeat(3,128).ToArray();
            var water=new double[128];
            var sources=new float[128];
            sources[Seed]=1;
            var columns=new Vector4[W*D];
            using var rows=File.CreateText(Path.Combine(dir,"relief-trees.csv"));
            rows.WriteLine("step,tile,water,heat,moisture,rate,spent,next_dose");
            var expected=new (TreeFuelState State,float Dose)[800,128];
            var screen=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveDisplay.compute");
            var screens=new Vector2[80][];
            Trial("flat",null,0);
            Trial("zero",atZero,0);
            Trial("clipped",raised,0);
            Trial("raised",raised,3);
            Trial("relief",terrain,3);

            void Trial(string name,int[] heights,int datum)
            {
                using var grove=heights==null ? GroveVolume.WithWind(air,exchange) :
                    GroveVolume.WithTerrain(air,exchange,heights,datum);
                using var display=new GroveDisplay(screen,2);
                int layers=N*(12+datum);
                var gas=new Vector2[W*D*layers];
                var v=new Vector3[gas.Length];
                var tags=new float[gas.Length];
                GrovePineStudy.Plant(stand,grove.Fuel,"patch",true,true);
                var ash=grove.TrackFallout(shader,sources);
                var occupied=Enumerable.Range(0,128).Where(i=>grove.Fuel[i]!=null).ToArray();
                if (occupied.Length!=59) throw new InvalidDataException("Wrong pine patch");
                for (int t=1;t<=winds.Length;t++)
                {
                    for (int step=0;step<GroveVolume.Interval;step++)
                        grove.Step(water,winds[t-1],grove.Tick==40 ? Seed : -1);
                    foreach (int i in occupied)
                    {
                        var tree=grove.Fuel[i];
                        if (name=="flat") expected[t-1,i]=(tree.Capture(),grove.Transfer(i));
                        if (name=="relief")
                            rows.WriteLine(FormattableString.Invariant($"{grove.Tick},{i},0,{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R},{tree.Spent:R},{grove.Transfer(i):R}"));
                        if (name!="zero" && name!="raised") continue;
                        var (original,dose)=expected[t-1,i];
                        if (tree.Remaining!=original.Remaining || tree.Heat!=original.Heat ||
                            tree.Moisture!=original.Moisture || tree.Rate!=original.Rate || dose!=grove.Transfer(i))
                            throw new InvalidDataException($"{name} height mismatch at {t}/{i}");
                    }
                    if (t%10!=0) continue;
                    display.Refresh(grove);
                    int frame=t/10-1;
                    var pixels=new Vector2[display.Field.count];
                    display.Field.GetData(pixels);
                    if (name=="flat") screens[frame]=pixels;
                    if ((name=="raised" || name=="zero") && !pixels.AsSpan().SequenceEqual(screens[frame]))
                        throw new InvalidDataException($"Display moved with datum at {t}");
                    grove.Gas.GetData(gas);
                    grove.VelocityField.GetData(v);
                    ash.ReadTags(tags);
                    ash.Columns.GetData(columns);
                    double smoke=0,tracer=0,land=0,pit=0,escaped=0,marked=0;
                    var floors=heights??atZero;
                    for (int z=0;z<D;z++)
                    for (int y=0;y<layers;y++)
                    for (int x=0;x<W;x++)
                    {
                        int i=x+W*(y+layers*z);
                        bool Solid(int u,int w) => floors[u/N+16*(w/N)]*N>y;
                        if (!(gas[i].x>=0 && gas[i].y>=0 && tags[i]>=0 && tags[i]<=gas[i].x+.00001f &&
                            float.IsFinite(gas[i].x+gas[i].y+v[i].x+v[i].y+v[i].z)))
                            throw new InvalidDataException($"Invalid air at {name} {t} {i}");
                        if (Solid(x,z) && (gas[i].x!=0 || gas[i].y!=0 || tags[i]!=0 ||
                            v[i].x!=0 || v[i].y!=0 || v[i].z!=0))
                            throw new InvalidDataException("Occupied solid cell");
                        if ((x+1<W && Solid(x+1,z) && v[i].x!=0) ||
                            (z+1<D && Solid(x,z+1) && v[i].z!=0))
                            throw new InvalidDataException("Flow through a cliff face");
                        smoke+=gas[i].x;
                        tracer+=tags[i];
                    }
                    smoke/=N*N*N;
                    tracer/=N*N*N;
                    for (int i=0;i<128;i++)
                    {
                        var (mass,part)=GroveFallout.Deposit(columns,i);
                        if (name=="relief" && terrain[i]==0) pit+=mass;
                        else land+=mass;
                        if (t%50==0)
                            map.WriteLine(FormattableString.Invariant($"{name},{t},{i%16},{i/16},{mass:R},{part:R}"));
                    }
                    foreach (var c in columns)
                    {
                        if (!(c.x>=0 && c.y>=0 && c.y<=c.x+.00001f && c.z>=0 && c.w>=0 && c.w<=c.z+.00001f))
                            throw new InvalidDataException("Invalid deposition");
                        escaped+=c.z;
                        marked+=(double)c.y+c.w;
                    }
                    double fuel=occupied.Sum(i=>grove.Fuel[i].Spent);
                    int dead=occupied.Count(i=>grove.Fuel[i].Damage==PineDamage.Exhausted);
                    int flames=occupied.Count(i=>grove.Fuel[i].Rate>0);
                    double err=grove.Fuel[Seed].Spent-tracer-marked;
                    if (Math.Abs(fuel-smoke-land-pit-escaped)>.001 || Math.Abs(err)>.001)
                        throw new InvalidDataException($"Unbalanced {name} {t}: {fuel-smoke-land-pit-escaped:R} {err:R}");
                    history.WriteLine(FormattableString.Invariant($"{name},{t},{fuel:R},{dead},{flames},{smoke:R},{land:R},{pit:R},{escaped:R},{err:R}"));
                    if (t==800)
                        Debug.Log($"RELIEF {name} {fuel:F6} spent, {dead} dead, {flames} burning, {land:F6} settled, {pit:F6} no ground, {grove.AirBufferBytes} air bytes");
                }
            }
        }
    }
}
