namespace Wildfire.Timberborn.Soap;

internal readonly record struct SoapFrame(float X, float Height, float Z, float Size, float Alpha, bool Burst);

// Time is visual only. A beaver can finish a wash in a few native ticks.
// Stop emitting on exit, but let already airborne bubbles finish their flight.
internal sealed class SoapMotion
{
    internal const int Count = 14;
    private const float PopTime = .17f;
    private float _age;
    private float _stop;
    private int _seed;

    internal void Start(int seed)
    {
        _age = 0;
        _stop = float.PositiveInfinity;
        _seed = seed;
    }

    internal void Advance(bool washing, float seconds, float speed)
    {
        if (!washing) _stop = Math.Min(_stop, _age);
        _age += Math.Clamp(seconds, 0, .06f) * Math.Clamp(speed, 0, 1.5f);
    }

    internal SoapFrame Sample(int index)
    {
        int key = _seed + index * 103;
        float flight = .86f + .71f * Unit(key);
        float cycle = flight + PopTime + .08f + .29f * Unit(key + 1);
        // A few suds are visible on the first frame, low on the fur.
        float first = (index - 3) * .103f;
        if (_age < first) return default;
        int lap = (int)((_age - first) / cycle);
        float birth = first + lap * cycle;
        float age = _age - birth;
        if (birth > _stop || age >= flight + PopTime) return default;

        key += lap * 739;
        float rise = Math.Clamp(age / flight, 0f, 1f);
        float pop = Math.Max(0f, (age - flight) / PopTime);
        float angle = Unit(key + 2) * (2 * MathF.PI);
        float reach = .14f + .11f * Unit(key + 3) + .13f * rise;
        float sway = .065f * MathF.Sin(angle + 5 * age);
        float height = .23f + rise * (.59f + .46f * Unit(key + 4)) + .035f * pop;
        float size = .084f + .082f * Unit(key + 5);
        float growth = Math.Min(1f, age * 6);
        float swell = Math.Max(0, 1 - (flight - age) * 12);
        size *= pop > 0 ? 1.35f + .72f * pop : growth * (1 + .22f * swell);
        return new(MathF.Sin(angle) * reach + sway, height, MathF.Cos(angle) * reach - sway * .5f,
            size, 1 - pop * pop, pop > 0);
    }

    private static float Unit(int key)
    {
        uint value = unchecked((uint)key * 2654435769u);
        value = unchecked((value ^ (value >> 16)) * 2246822519u);
        return (value >> 8) * (1f / 16777216f);
    }
}
