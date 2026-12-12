using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    // Rotate first position and direction so dispatch order is balanced.
    // Each timed block includes four heat readbacks and no map readback.
    public static class GroveAshCost
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var input=new GroveWeatherReplay(dir);
            var settle=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/GroveFallout.compute");
            using var control=new GroveWeatherReplay.Trial(input,101,240,0);
            using var clear=new GroveWeatherReplay.Trial(input,101,240,0);
            using var mixed=new GroveWeatherReplay.Trial(input,101,240,0);
            var tags=new float[GroveFuel.Count];
            clear.TrackFallout(settle,tags);
            tags[101]=1;
            mixed.TrackFallout(settle,tags);
            var runs=new[]{control,clear,mixed};
            var times=new double[3];
            using var output=File.CreateText(Path.Combine(dir,"ash-cost.csv"));
            output.WriteLine("tick,first,second,base_ms,clear_ms,mixed_ms");
            var timer=new Stopwatch();
            for (int i=0;i<200;i++)
            {
                int sign=i%2==0 ? 1 : 2;
                for (int n=0;n<3;n++)
                {
                    int index=(i+n*sign)%3;
                    var run=runs[index];
                    timer.Restart();
                    for (int j=0;j<4;j++) run.Advance(false);
                    timer.Stop();
                    times[index]=timer.Elapsed.TotalMilliseconds;
                }
                foreach (int tile in input.Sites)
                {
                    var state=control.Tree(tile).Capture();
                    var dose=control.NextDose(tile);
                    for (int n=1;n<3;n++)
                    {
                        var tree=runs[n].Tree(tile);
                        if (tree.Heat!=state.Heat || tree.Remaining!=state.Remaining || tree.Rate!=state.Rate ||
                            tree.Moisture!=state.Moisture || runs[n].NextDose(tile)!=dose)
                            throw new InvalidDataException($"Fire mismatch at {tile} and tick {control.Tick}");
                    }
                }
                output.WriteLine(FormattableString.Invariant($"{control.Tick},{i%3},{(i+sign)%3},{times[0]:F4},{times[1]:F4},{times[2]:F4}"));
            }
            if (Math.Abs(control.Spent-296.906812)>.001) throw new InvalidDataException("Unexpected dry fire");
            Debug.Log($"ASH COST 200 matching blocks with and without fallout, spent {control.Spent:F6}");
        }
    }
}
