namespace Wildfire.Timberborn.FireResponse.Presentation;

// Time in game seconds. One short pulse followed by a fan of smaller impact drops.
// These curves are presentation only. A deposit back into storage has no fire receipt.
internal static class BucketPour
{
    internal const float Lift = .095f;
    internal const float Release = .18f;
    internal const float Flight = .295f;
    internal const float Impact = Lift + Flight;
    internal const float Spray = .34f;
    internal const float Duration = Impact + Release + Spray;

    internal static bool Starts(BucketView prior, BucketView current, bool applied) =>
        prior == BucketView.Full && current == BucketView.Empty && applied;

    internal static float Advance(float elapsed, float delta, float speed) =>
        elapsed + delta * Math.Clamp(speed, 0, 2);

    internal static float Tilt(float elapsed)
    {
        var ramp = Math.Clamp(Math.Min(elapsed / Lift, (Lift + Release + .32f - elapsed) / .32f), 0, 1);
        return ramp * ramp * (3 - 2 * ramp);
    }

    internal static float Progress(float elapsed, float lag, bool spray) =>
        (elapsed - (spray ? Impact : Lift) - Release * lag) / (spray ? Spray : Flight);

    internal static float Arc(float progress) => 4 * progress * (1 - progress);
}
