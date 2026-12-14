namespace Wildfire.Core;

public readonly record struct FireSimWind(float DirectionX, float DirectionY, float Strength)
{
    public static FireSimWind None { get; } = new(0f, 0f, 0f);

    // Both observations are normalized by the burn review. Allow small
    // float round trips through a native save, but never cross calm air.
    public bool MatchesForIgnition(FireSimWind current) =>
        (Strength == 0) == (current.Strength == 0) &&
        Math.Abs(DirectionX - current.DirectionX) <= 0.00001f &&
        Math.Abs(DirectionY - current.DirectionY) <= 0.00001f &&
        Math.Abs(Strength - current.Strength) <= 0.00001f;

    public FireSimWind Normalized()
    {
        float length = MathF.Sqrt((DirectionX * DirectionX) + (DirectionY * DirectionY));
        if (length <= 0.0001f || Strength <= 0f)
        {
            return None;
        }

        return new FireSimWind(
            DirectionX / length,
            DirectionY / length,
            Math.Clamp(Strength, 0f, 1f));
    }
}
