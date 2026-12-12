namespace Wildfire.Timberborn.FireResponse.Presentation;

// Visual travel times in game seconds. The simulation already owns the water
// when either effect starts. The release interval controls the length of the jet.
internal readonly record struct WaterPulse(string Name, float Lift, float Release, float Flight,
    float Height, float Spread, float Radius)
{
    internal static readonly WaterPulse Bucket = new("Wildfire.BucketSplash", .095f, .18f, .295f, .315f, .1f, .046f);
    internal static readonly WaterPulse Sprayer = new("Wildfire.WardenSpray", 0, .32f, .17f, .045f, .035f, .024f);
    internal const float Spray = .34f;
    internal float Impact => Lift + Flight;
    internal float Duration => Impact + Release + Spray;

    internal static float Advance(float elapsed, float delta, float speed) =>
        elapsed + delta * Math.Clamp(speed, 0, 2);

    internal float Progress(float elapsed, float lag, bool spray) =>
        (elapsed - (spray ? Impact : Lift) - Release * lag) / (spray ? Spray : Flight);

    internal static float Arc(float progress) => 4 * progress * (1 - progress);
}
