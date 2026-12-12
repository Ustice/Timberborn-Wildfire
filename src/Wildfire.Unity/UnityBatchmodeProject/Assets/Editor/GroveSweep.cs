using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wildfire.Playground
{
    public static class GroveSweep
    {
        private const int Samples=500;
        private static readonly int[] Offsets={10,0,8,13,12,2,11,6,9,14,7,1,4,3,5};

        public static void Run() => Measure(false);
        public static void Trimmed() => Measure(true);

        private static void Measure(bool trim)
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var input=new GroveWeatherReplay(dir);
            var windows=File.ReadAllLines(Path.Combine(dir,"windows.csv"));
            // Sample the reference, a strip tree and a far-side tree first.
            var seeds=input.Sites.OrderBy(i=>i==67 ? -3 : i==23 ? -2 : i==44 ? -1 : i*47%131).ToArray();
            using var file=new StreamWriter(new FileStream(Path.Combine(dir,"sweep.csv"),
                FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            file.WriteLine("tile,offset_s,outlet_s,trigger_tick,ignited,dead,burning,peak,spent,dead_tiles");
            int cases=0, triggered=0, skipped=0;
            foreach (int seed in seeds)
            {
                foreach (int w in Offsets)
                {
                    int first=Trial(seed,w,0,0);
                    if (first>0)
                    {
                        Trial(seed,w,12,first);
                        Trial(seed,w,72,first);
                        triggered++;
                    }
                    cases++;
                    file.Flush();
                }
                Debug.Log($"SWEEP {cases} cases, {triggered} paired interventions, last seed {seed}, skipped {skipped} ticks");
            }

            int Trial(int seed,int window,int delay,int expected)
            {
                using var trial=new GroveWeatherReplay.Trial(input,seed,window*30,delay);
                while (trial.Tick<Samples && trial.Cold==0) trial.Advance(trim);
                skipped+=Samples-trial.Tick;
                if (delay>0 && trial.Trigger!=expected) throw new InvalidDataException("Trigger diverged before treatment");
                string metrics=trial.Metrics();
                if (seed==67 && delay==0 && windows[window+1]!=$"native,{window*30},{metrics.Substring(0,metrics.LastIndexOf(','))}")
                    throw new InvalidDataException($"Reference mismatch at window {window}: {metrics}");
                file.WriteLine($"{seed},{window*30},{delay},{trial.Trigger},{metrics}");
                return trial.Trigger;
            }
        }
    }
}
