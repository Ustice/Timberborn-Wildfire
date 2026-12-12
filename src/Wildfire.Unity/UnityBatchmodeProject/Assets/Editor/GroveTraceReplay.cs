using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Audit the recorded wind case using the actual depth under every pine,
    // including zeros outside the strip. Feed no other host observations back.
    public static class GroveTraceReplay
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var input=new GroveWeatherReplay(dir);
            int seed=ReadInt("spark-tile"), offset=ReadInt("weather-start");
            using var trial=new GroveWeatherReplay.Trial(input,seed,offset,0);
            using var reader=File.OpenText(Path.Combine(dir,"trees.csv"));
            if (reader.ReadLine()!="step,tile,water,heat,moisture,rate,spent,next_dose")
                throw new InvalidDataException("Expected a native tree trace");

            var depth=new double[GroveFuel.Count];
            var expected=new string[GroveFuel.Count];
            int end=input.Length-offset/30*50;
            for (int t=1;t<=end;t++)
            {
                foreach (int i in input.Sites)
                {
                    string line=reader.ReadLine();
                    string[] r=line?.Split(',');
                    if (r==null || r.Length!=8 || int.Parse(r[0])!=t*GroveVolume.Interval || int.Parse(r[1])!=i)
                        throw new InvalidDataException($"Missing tree {i} at tick {t}");
                    expected[i]=line;
                    depth[i]=float.Parse(r[2],CultureInfo.InvariantCulture);
                    if (!(depth[i]>=0 && depth[i]<=1)) throw new InvalidDataException("Invalid water");
                }
                trial.AdvanceRecorded(depth,t-1);
                foreach (int i in input.Sites)
                {
                    TreeFuel tree=trial.Tree(i);
                    string observed=FormattableString.Invariant($"{t*GroveVolume.Interval},{i},{depth[i]:R},{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R},{tree.Spent:R},{trial.NextDose(i):R}");
                    if (observed!=expected[i])
                        throw new InvalidDataException($"Diverged at {t}/{i} expected {expected[i]} observed {observed}");
                }
            }
            if (reader.ReadLine()!=null) throw new InvalidDataException("Trailing observations");
            Debug.Log($"TRACE {input.Sites.Length*end} native tree samples matched, result {trial.Metrics()}");

            int ReadInt(string name) => int.Parse(File.ReadAllText(Path.Combine(dir,name)));
        }
    }
}
