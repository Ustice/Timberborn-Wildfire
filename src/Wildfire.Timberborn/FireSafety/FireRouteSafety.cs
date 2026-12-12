namespace Wildfire.Timberborn.FireSafety;

public readonly record struct FireRouteSample(float Distance, int Risk);

public static class FireRouteSafety
{
    // Safe risk is 0..1. -1 denotes unavailable/out-of-world observation.
    public static bool CanTraverse(IReadOnlyList<FireRouteSample> samples, bool escaping)
    {
        if (samples.Count == 0) return false;
        var exposure = new Wildfire.Core.RouteExposure(samples[0].Risk, escaping);
        foreach (var sample in samples)
            if (!exposure.Accept(sample.Distance, sample.Risk)) return false;
        return exposure.Safe;
    }
}
