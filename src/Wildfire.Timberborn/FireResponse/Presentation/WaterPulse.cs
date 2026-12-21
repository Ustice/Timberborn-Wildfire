namespace Wildfire.Timberborn.FireResponse.Presentation;

// Visual travel times in game seconds. The simulation already owns the water
// when either effect starts. The release interval controls the length of the jet.
internal readonly record struct WaterPulse(string Name, float Lift, float Release, float Flight,
    float Height, float Spread, float Radius)
{
    internal static readonly WaterPulse Bucket = new("Wildfire.BucketSplash", .095f, .165f, .36f, .46f, .18f, .074f);
    internal static readonly WaterPulse Sprayer = new("Wildfire.WardenSpray", 0, .46f, .19f, .035f, .53f, .025f);
    internal const float Spray = .34f;
    internal float Impact => Lift + Flight;
    internal float Duration => Impact + Release + Spray;

    internal static float Advance(float elapsed, float delta, float speed) =>
        elapsed + delta * Math.Clamp(speed, 0, 2);

    internal float Progress(float elapsed, float lag, bool spray) =>
        (elapsed - (spray ? Impact : Lift) - Release * lag) / (spray ? Spray : Flight);

    // A capped half-width keeps even a long shot on the intended tree.
    internal float HalfWidth(float distance, float travel) =>
        Math.Min(Spread, .32f * distance) * travel;

    internal static float Arc(float progress) => 4 * progress * (1 - progress);
}
