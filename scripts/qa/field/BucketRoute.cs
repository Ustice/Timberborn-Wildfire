using System;
using System.IO;

namespace Wildfire.Research;

// Idealized service times in host ticks. No passing through a busy worker.
// This predicts when a bucket could arrive. It does not command any actor.
internal sealed class BucketRoute
{
    private readonly double distance, empty, loaded;

    public BucketRoute(double tiles, double emptySpeed, double loadedSpeed)
    {
        if (!(tiles>0 && emptySpeed>0 && loadedSpeed>0 && double.IsFinite(tiles+emptySpeed+loadedSpeed)))
            throw new ArgumentOutOfRangeException();
        distance=tiles;
        empty=emptySpeed;
        loaded=loadedSpeed;
    }

    // Everyone starts at the source. The single tap and outlet each take
    // one tick. Other workers can be in transit at the same time.
    public double[] Runners(int staff, int buckets)
    {
        if (staff<1 || buckets<1) throw new ArgumentOutOfRangeException();
        var arrival=new double[buckets];
        double tap=0, outlet=0;
        for (int i=0;i<buckets;i++)
        {
            double ready=i<staff ? 0 : arrival[i-staff]+distance/empty;
            tap=Math.Max(tap,ready)+1;
            outlet=Math.Max(outlet,tap+distance/loaded)+1;
            arrival[i]=outlet;
        }
        return arrival;
    }

    // Each worker shuttles along an equal leg. Both hands are occupied
    // during a swap. An empty bucket travels back on each return leg.
    public double[] Relay(int staff, int buckets, double reach, double swap)
    {
        if (staff<1 || buckets<1 || !(reach>=0 && swap>=0 && double.IsFinite(reach+swap)))
            throw new ArgumentOutOfRangeException();
        double leg=(distance-(staff-1)*reach)/staff;
        if (leg<0) throw new ArgumentException("Line longer than the route");
        var arrival=new double[buckets];
        var ready=new double[staff];
        for (int i=0;i<staff;i++) ready[i]=i*(leg+reach)/empty;
        for (int i=0;i<buckets;i++)
        {
            double time=ready[0]+1;
            for (int j=0;j<staff;j++)
            {
                time+=leg/loaded;
                if (j+1<staff) time=Math.Max(time,ready[j+1])+swap;
                else time+=1;
                ready[j]=time+leg/empty;
            }
            arrival[i]=time;
        }
        return arrival;
    }
}

// A paid six-load response in the disposable tile 101 trial.
internal sealed class BucketPlan
{
    private readonly int[] steps;
    public bool Relay { get; }
    public int Height { get; }
    public string Name => Relay ? "Relay" : "Runners";
    public ReadOnlySpan<int> PourSteps => steps;

    public BucketPlan(bool relay,int height)
    {
        if (height<1 || height>4) throw new InvalidDataException("Expected walls one to four tiles high");
        Height=height;
        Relay=relay;
        var route=new BucketRoute(23,1.62,.8505);
        var arrivals=relay ? route.Relay(3,6,1,1) : route.Runners(3,6);
        steps=Array.ConvertAll(arrivals,t=>4*(int)Math.Ceiling(t));
    }

    public int Delivered(int elapsedSteps)
    {
        int count=0;
        while (count<steps.Length && steps[count]<=elapsedSteps) count++;
        return count;
    }
}
