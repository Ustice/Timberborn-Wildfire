using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // The tag is a passive tracer. No native contamination is applied.
    public sealed class GroveAshStudy
    {
        private const int Scale=GroveVolume.Scale;
        private readonly float[] fractions=new float[GroveFuel.Count];
        private readonly Vector4[] columns=new Vector4[GroveFuel.Count*Scale*Scale];
        private readonly Vector2[] gas=new Vector2[GroveFuel.Count*12*Scale*Scale*Scale];
        private readonly float[] tagged=new float[GroveFuel.Count*12*Scale*Scale*Scale];
        private readonly TextWriter history,atlas;
        private readonly string name;
        private GroveFallout ash;
        private double previous,previousTagged,marked;
        private readonly double[] spent=new double[GroveFuel.Count];
        private float[][] historyMasks;

        private GroveAshStudy(string name,Func<int,float> fraction,TextWriter history,TextWriter atlas)
        {
            this.name=name;
            this.history=history;
            this.atlas=atlas;
            for (int i=0;i<fractions.Length;i++) fractions[i]=fraction(i);
        }

        public static void Run() => Study(false);
        public static void Soil() => Study(true);

        private static void Study(bool soil)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            int seed=int.Parse(File.ReadAllText(Path.Combine(dir,"spark-tile")));
            using var history=File.CreateText(Path.Combine(dir,"ash.csv"));
            using var atlas=File.CreateText(Path.Combine(dir,"deposits.csv"));
            history.WriteLine("case,tick,fuel,air,ash,escape,tagged_fuel,tagged_air,tagged_ash,tagged_escape");
            atlas.WriteLine("case,tick,x,y,ash,tagged");
            void Case(string label,Func<int,float> fraction) =>
                GroveTraceReplay.Replay(true,true,new GroveAshStudy(label,fraction,history,atlas));
            if (soil)
            {
                var rows=File.ReadAllLines(Path.Combine(dir,"sources.csv"));
                var masks=new float[800][];
                int last=-1;
                foreach (var line in rows)
                {
                    var values=line.Split(',');
                    int step=int.Parse(values[0]);
                    if (values.Length!=2 || values[1].Length!=GroveFuel.Count ||
                        step<0 || step<=last || step%4!=0 || step/4>=masks.Length ||
                        values[1].Any(c=>c!='0' && c!='1')) throw new InvalidDataException("Invalid source mask");
                    masks[step/4]=values[1].Select(c=>c=='1' ? 1f : 0f).ToArray();
                    last=step;
                }
                if (masks[0]==null) throw new InvalidDataException("Missing initial mask");
                var study=new GroveAshStudy("soil",i=>0,history,atlas){historyMasks=masks};
                GroveTraceReplay.Replay(true,true,study);
                Case("clean",i=>0);
                return;
            }
            Case("spark",i=>i==seed ? 1 : 0);
            Case("others",i=>i==seed ? 0 : 1);
            Case("all",i=>1);
            Case("clean",i=>0);
        }

        internal void Start(GroveWeatherReplay.Trial trial) =>
            ash=trial.TrackFallout(AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute"),fractions);

        internal void Prepare(int tick)
        {
            if (historyMasks==null || historyMasks[tick]==null) return;
            historyMasks[tick].CopyTo(fractions,0);
            ash.UpdateSources(fractions);
        }

        internal void Observe(GroveWeatherReplay.Trial trial)
        {
            if (historyMasks!=null)
            {
                for (int i=0;i<fractions.Length;i++)
                {
                    double current=trial.Tree(i)?.Spent ?? 0;
                    marked+=(current-spent[i])*fractions[i];
                    spent[i]=current;
                }
            }
            if (trial.Tick%10!=0) return;
            trial.MeasureAirHeat(gas);
            ash.Airborne.GetData(tagged);
            ash.Columns.GetData(columns);
            double smoke=0,tracer=0,deposit=0,dirty=0,escaped=0,outside=0;
            for (int i=0;i<gas.Length;i++)
            {
                Check(gas[i].x,tagged[i]);
                smoke+=gas[i].x;
                tracer+=tagged[i];
            }
            smoke/=Scale*Scale*Scale;
            tracer/=Scale*Scale*Scale;
            foreach (var value in columns)
            {
                Check(value.x,value.y);
                Check(value.z,value.w);
                deposit+=value.x;
                dirty+=value.y;
                escaped+=value.z;
                outside+=value.w;
            }
            double fuel=trial.Spent;
            if (historyMasks==null) marked=Enumerable.Range(0,fractions.Length).Sum(i=>fractions[i]*(trial.Tree(i)?.Spent ?? 0));
            history.WriteLine(FormattableString.Invariant($"{name},{trial.Tick},{fuel:R},{smoke:R},{deposit:R},{escaped:R},{marked:R},{tracer:R},{dirty:R},{outside:R}"));
            if (deposit<previous || dirty<previousTagged ||
                Math.Abs(fuel-smoke-deposit-escaped)>.001 || Math.Abs(marked-tracer-dirty-outside)>.001)
                throw new InvalidDataException($"Mass balance failed for {name} at {trial.Tick}");
            previous=deposit;
            previousTagged=dirty;
            if (trial.Tick%50==0) Map(trial.Tick);
            if (trial.Tick==800)
                Debug.Log($"ASH {name} emitted={fuel:F6} smoke={smoke:F6} deposited={deposit:F6} escape={escaped:F6} tagged={dirty:F6}");
        }

        private static void Check(float total,float part)
        {
            if (!(total>=0 && part>=0 && part<=total+1e-5f && float.IsFinite(total)))
                throw new InvalidDataException($"Bad tagged fraction {part:R}/{total:R}");
        }

        private void Map(int tick)
        {
            for(int y=0;y<GroveFuel.Depth;y++)
            for(int x=0;x<GroveFuel.Width;x++)
            {
                var (total,part)=GroveFallout.Deposit(columns,x+y*GroveFuel.Width);
                atlas.WriteLine(FormattableString.Invariant($"{name},{tick},{x},{y},{total:R},{part:R}"));
            }
        }
    }
}
