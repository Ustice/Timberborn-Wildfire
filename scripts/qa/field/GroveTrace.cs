using System;
using System.Diagnostics;
using System.IO;
using Wildfire.Playground;

namespace Wildfire.Research;

// Only postpone the transfer that supplies the next host tick. The current
// tick's water, heat, fuel and rate must still be captured before any edits.
internal sealed class GroveTrace : IDisposable
{
    private readonly StreamWriter trees;
    private readonly StreamWriter timings;
    private readonly GroveVolume grove;
    private readonly double[] water;
    private readonly bool paired;
    private int queued;
    private double submitMs;

    internal GroveTrace(string path,GroveVolume grove,double[] water,GroveTrial trial)
    {
        this.grove=grove;
        this.water=water;
        trees=Create("trees.csv");
        trees.WriteLine("step,tile,water,heat,moisture,rate,spent,next_dose");
        paired=trial.ProfileExchange;
        if (paired || trial.Forest)
        {
            timings=Create("exchange.csv");
            timings.WriteLine("step,deferred,submit_ms,collect_ms");
        }

        StreamWriter Create(string name) => new(new FileStream(Path.Combine(path,name),
            FileMode.CreateNew,FileAccess.Write,FileShare.Read));
    }

    // Alternate AB then BA so each pair has nearly identical fire activity.
    internal bool Defer => timings!=null && (!paired || (grove.Tick/GroveVolume.Interval)%4 is 1 or 2);

    internal void Record(bool deferred,double elapsed)
    {
        if (queued!=0) throw new InvalidOperationException("Missed a trace boundary");
        if (deferred)
        {
            queued=grove.Tick;
            submitMs=elapsed;
            return;
        }
        timings?.WriteLine(FormattableString.Invariant($"{grove.Tick},0,{elapsed:R},0"));
        WriteTrees();
    }

    internal void Collect()
    {
        if (queued==0) return;
        if (grove.Tick!=queued) throw new InvalidOperationException("Advanced before reading an exchange");
        var watch=Stopwatch.StartNew();
        grove.CollectTransfer();
        watch.Stop();
        timings.WriteLine(FormattableString.Invariant($"{queued},1,{submitMs:R},{watch.Elapsed.TotalMilliseconds:R}"));
        queued=0;
        WriteTrees();
    }

    private void WriteTrees()
    {
        for (int i=0;i<water.Length;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null) continue;
            trees.WriteLine(FormattableString.Invariant($"{grove.Tick},{i},{water[i]:R},{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R},{tree.Spent:R},{grove.Transfer(i):R}"));
        }
    }

    public void Dispose()
    {
        trees.Dispose();
        timings?.Dispose();
    }
}
