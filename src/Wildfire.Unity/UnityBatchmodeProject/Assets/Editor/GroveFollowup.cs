using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wildfire.Playground
{
    // Follow every release from an outside spark until the record ends,
    // then cycle back to the beginning for a common twelve-minute horizon.
    public static class GroveFollowup
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var input=new GroveWeatherReplay(dir);
            var runs=File.ReadLines(Path.Combine(dir,"sweep.csv")).Skip(1)
                .Select(line=>line.Split(',')).Where(r=>int.Parse(r[0])%16!=7 && int.Parse(r[3])>0).ToArray();
            if (runs.Length!=183) throw new InvalidDataException("Unexpected follow-up inputs");
            using var file=new StreamWriter(new FileStream(Path.Combine(dir,"follow.csv"),
                FileMode.CreateNew,FileAccess.Write,FileShare.Read));
            file.WriteLine("tile,offset_s,outlet_s,trigger_tick,tick,ignited,dead,burning,peak,spent,dead_tiles,last_flame,cold,air_heat,limit");
            var gas=new Vector2[16*12*8*GroveVolume.Scale*GroveVolume.Scale*GroveVolume.Scale];
            int count=0;
            foreach (var row in runs)
            {
                int seed=int.Parse(row[0]), offset=int.Parse(row[1]), delay=int.Parse(row[2]), expected=int.Parse(row[3]);
                using var trial=new GroveWeatherReplay.Trial(input,seed,offset,delay);
                double measured=0,limit=0,atRest=0;
                while (trial.Tick<input.Length)
                {
                    trial.Advance(true);
                    int tick=trial.Tick;
                    if (trial.Cold==tick)
                    {
                        limit=trial.HeatLimit;
                        atRest=trial.Spent;
                        measured=trial.MeasureAirHeat(gas);
                        if (measured>limit+1e-6) throw new InvalidDataException($"Heat {measured} exceeded limit {limit}");
                    }
                    if (tick!=500 && tick!=input.Length-offset*5/3 && tick!=input.Length) continue;
                    if (trial.Cold!=0 && (trial.LastFlame>=trial.Cold || trial.Spent!=atRest))
                        throw new InvalidDataException($"Fuel changed after cooling at {seed}/{offset}/{delay}");
                    string metrics=trial.Metrics();
                    if (trial.Trigger!=expected || (tick==500 && metrics!=string.Join(",",row,4,6)))
                        throw new InvalidDataException($"Reference mismatch at {seed}/{offset}/{delay}: {metrics} vs {string.Join(",",row)}");
                    file.WriteLine(FormattableString.Invariant($"{seed},{offset},{delay},{trial.Trigger},{tick},{metrics},{trial.LastFlame},{trial.Cold},{measured:R},{limit:R}"));
                }
                if (++count%3==0)
                {
                    file.Flush();
                    Debug.Log($"FOLLOW {count/3} matched sets verified through 720 seconds");
                }
            }
        }
    }
}
