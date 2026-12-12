using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // One recorded weather input, fresh air and identical fuel per replay.
    internal sealed class GroveWeatherReplay
    {
        private readonly ComputeShader air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
        private readonly ComputeShader exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
        private readonly string[] pines;
        private readonly Vector2[] wind;
        private readonly double[][] curve;
        internal readonly int[] Sites;
        internal int Length => wind.Length;

        public GroveWeatherReplay(string directory)
        {
            pines=File.ReadAllLines(Path.Combine(directory,"pines.csv"));
            wind=File.ReadLines(Path.Combine(directory,"wind.csv")).Skip(1).Select(line=>
            {
                var row=line.Split(',');
                float Read(int i) => float.Parse(row[i],CultureInfo.InvariantCulture);
                return new Vector2(Read(1),-Read(2))*Read(3);
            }).ToArray();
            curve=File.ReadLines(Path.Combine(directory,"water-curve.csv")).Skip(1)
                .Select(line=>line.Split(',').Select(x=>double.Parse(x,CultureInfo.InvariantCulture)).ToArray()).ToArray();
            var stand=new GroveFuel();
            GrovePineStudy.Plant(pines,stand,"patch",true,true);
            Sites=Enumerable.Range(0,GroveFuel.Count).Where(i=>stand[i]!=null).ToArray();
            if (Sites.Length!=59 || wind.Length!=1200 || curve.Length!=140 || GroveCooling.Interval!=GroveVolume.Interval)
                throw new InvalidDataException("Unexpected replay inputs");
        }

        public sealed class Trial : IDisposable
        {
            private readonly GroveWeatherReplay input;
            private readonly double[] water=new double[GroveFuel.Count];
            private readonly float[] dose=new float[GroveFuel.Count];
            private readonly GroveCooling cooling=new GroveCooling();
            private readonly GroveVolume grove;
            private readonly int seed,offset,mode;
            public int Trigger { get; private set; }
            public int LastFlame { get; private set; }
            public int Cold { get; private set; }
            public int Tick => grove.Tick/GroveVolume.Interval;
            public double HeatLimit => cooling.AirHeatLimit;
            public double Spent => input.Sites.Sum(i=>grove.Fuel[i].Spent);
            private int peak,burning;

            public Trial(GroveWeatherReplay input,int seed,int seconds,int delay)
            {
                this.input=input;
                this.seed=seed;
                offset=seconds/30*50;
                if (!input.Sites.Contains(seed) || seconds%30!=0 || seconds<0 || seconds>420)
                    throw new InvalidDataException("Unexpected spark or wind offset");
                mode=delay switch {0=>0,12=>1,72=>2,_=>throw new InvalidDataException("Unknown outlet")};
                grove=GroveVolume.WithWind(input.air,input.exchange);
                try { GrovePineStudy.Plant(input.pines,grove.Fuel,"patch",true,true); }
                catch { grove.Dispose(); throw; }
            }

            internal GroveFallout TrackFallout(ComputeShader shader,float[] sources) =>
                grove.TrackFallout(shader,sources);

            internal TreeFuel Tree(int tile) => grove.Fuel[tile];
            internal float NextDose(int tile) => grove.Transfer(tile);

            public void AdvanceRecorded(ReadOnlySpan<double> depth, int weatherTick)
            {
                if (mode!=0 || depth.Length!=water.Length)
                    throw new InvalidDataException("Cannot mix native depth with a scripted outlet");
                depth.CopyTo(water);
                Exchange(false,weatherTick);
            }

            public void Advance(bool observeCooling)
            {
                if (mode>0 && Trigger>0)
                {
                    int k=Tick-Trigger;
                    double depth=k<input.curve.Length ? input.curve[k][mode] : 0;
                    for (int i=7;i<water.Length;i+=GroveFuel.Width) water[i]=depth;
                }
                Exchange(observeCooling,Tick);
            }

            private void Exchange(bool observeCooling,int sample)
            {
                if (sample<0 || sample>=input.Length)
                    throw new InvalidDataException("Wind sample outside the replay");
                Vector2 flow=input.wind[(offset+sample)%input.Length];
                for (int j=0;j<GroveVolume.Interval;j++)
                    grove.Step(water,flow,grove.Tick==40 ? seed : -1);
                burning=0;
                foreach (int i in input.Sites)
                {
                    if (grove.Fuel[i].Rate<=0) continue;
                    burning++;
                    if (Trigger==0 && i%GroveFuel.Width==7) Trigger=Tick;
                }
                peak=Math.Max(peak,burning);
                if (burning>0) LastFlame=Tick;
                if (!observeCooling || Cold!=0) return;
                for (int i=0;i<dose.Length;i++) dose[i]=grove.Transfer(i);
                if (cooling.CanEnd(grove.Tick,grove.Fuel,dose) && grove.Tick>40) Cold=Tick;
            }

            public string Metrics()
            {
                int hits=input.Sites.Count(i=>grove.Fuel[i].Spent>0);
                var lost=input.Sites.Where(i=>grove.Fuel[i].Damage==PineDamage.Exhausted).ToArray();
                return FormattableString.Invariant($"{hits},{lost.Length},{burning},{peak},{Spent:F6},{string.Join(" ",lost)}");
            }

            // Audit only. The estimator and the trimmed sweep skip this download.
            public double MeasureAirHeat(Vector2[] gas)
            {
                if (gas.Length!=grove.Gas.count) throw new InvalidDataException("Wrong audit volume");
                grove.Gas.GetData(gas);
                double measured=0;
                foreach (var cell in gas)
                {
                    if (!(cell.y>=0)) throw new InvalidDataException("Invalid temperature");
                    measured+=cell.y;
                }
                return measured/(GroveVolume.Scale*GroveVolume.Scale*GroveVolume.Scale);
            }

            public void Dispose() => grove.Dispose();
        }
    }
}
