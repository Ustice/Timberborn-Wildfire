namespace Wildfire.Timberborn.FireResponse.Presentation;

// Time in game seconds. One short pulse followed by a fan of smaller impact drops.
// These curves are presentation only. A deposit back into storage has no fire receipt.
internal static class BucketPour
{
    internal static bool Starts(BucketView prior, BucketView current, bool applied) =>
        prior == BucketView.Full && current == BucketView.Empty && applied;

    internal static float Tilt(float elapsed)
    {
        var pulse = WaterPulse.Bucket;
        var ramp = Math.Clamp(Math.Min(elapsed / pulse.Lift, (pulse.Lift + pulse.Release + .32f - elapsed) / .32f), 0, 1);
        return ramp * ramp * (3 - 2 * ramp);
    }

    // A stream leaves over part of the release interval. Its rings run
    // from the earliest drop still in flight to the last one out of the pail.
    internal static (float Front, float Back) Airborne(float elapsed, float first, float length)
    {
        var pulse = WaterPulse.Bucket;
        float age = elapsed - pulse.Lift - first * pulse.Release;
        float duration = length * pulse.Release;
        return (Math.Clamp((age - pulse.Flight) / duration, 0, 1), Math.Clamp(age / duration, 0, 1));
    }
}
