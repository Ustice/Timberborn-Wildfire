using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Move a single weather transition while keeping the native water
    // traces, seed and all preceding weather fixed. Never cycle the record.
    public static class GroveShift
    {
        private static readonly int[] Trunks={23,39,55,71,103};
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var input=new GroveWeatherReplay(dir);
            var lines=File.ReadAllLines(Path.Combine(dir,"trunks.csv"));
            if (lines.Length!=2401 || lines[0]!="delay,tick,23,39,55,71,103")
                throw new InvalidDataException("Expected three native water traces");
            using var output=new StreamWriter(new FileStream(Path.Combine(dir,"shift.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            output.WriteLine("shift_tick,outlet_s,first_73,spent_73,first_74,spent_74,ignited,dead,burning,peak,spent,dead_tiles");
            // Resolve the 15-second interval where the short plan changed outcome,
            // then test shifts far enough to remove the second weather interval.
            var changes=new[]{367,267,352,357,362,372,377,382,392,417,467,517,710}
                .Concat(Enumerable.Range(317,26)).ToArray();
            int row=1;
            foreach (int hold in new[]{0,12,72})
            {
                var hydrograph=new double[800][];
                for (int t=0;t<800;t++)
                {
                    string[] cells=lines[row++].Split(',');
                    if (cells.Length!=7 || int.Parse(cells[0])!=hold || int.Parse(cells[1])!=t+1)
                        throw new InvalidDataException("Misaligned native water trace");
                    var depth=hydrograph[t]=new double[GroveFuel.Count];
                    for (int j=0;j<Trunks.Length;j++)
                    {
                        double value=float.Parse(cells[j+2],CultureInfo.InvariantCulture);
                        if (!(value>=0 && value<=1) || (value>0 && (hold==0 || t<181)))
                            throw new InvalidDataException("Invalid trunk depth");
                        depth[Trunks[j]]=value;
                    }
                }
                foreach (int shift in changes)
                {
                    using var trial=new GroveWeatherReplay.Trial(input,101,240,0);
                    int a=0,b=0;
                    for (int t=0;t<800;t++)
                    {
                        // The first new wind is read at t=367 (220.2s).
                        // Only the interval [267,710) is under test.
                        int weather=t<267 || t>=710 ? t : t<shift ? 366 : 367;
                        trial.AdvanceRecorded(hydrograph[t],weather);
                        if (a==0 && trial.Tree(73).Spent>0) a=t+1;
                        if (b==0 && trial.Tree(74).Spent>0) b=t+1;
                    }
                    if (trial.Trigger!=181) throw new InvalidDataException("Mismatched trigger");
                    string metrics=trial.Metrics();
                    output.WriteLine(FormattableString.Invariant($"{shift},{hold},{a},{trial.Tree(73).Spent:F6},{b},{trial.Tree(74).Spent:F6},{metrics}"));
                    output.Flush();
                    Debug.Log($"SHIFT {shift} {hold} {a} {b} {metrics}");
                }
            }
        }
    }
}
