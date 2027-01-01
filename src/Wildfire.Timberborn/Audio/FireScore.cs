namespace Wildfire.Timberborn.Audio;

internal readonly record struct ScoreEvents(bool Workshop, bool Building);

// First five values index the sections of a single performance.
internal enum Passage { Spark, Spread, Building, Crisis, Relief, Silent }

internal sealed class FireScore
{
    internal Passage Current { get; private set; } = Passage.Silent;
    private float _building, _quiet, _cooldown, _holding;

    // Unscaled, unpaused seconds. A new threat interrupts a quieter passage,
    // while changes around a threshold must persist before the music eases.
    internal bool Advance(int cells, ScoreEvents events, float elapsed)
    {
        _cooldown = Math.Max(0, _cooldown - elapsed);
        bool sting = events.Workshop && _cooldown == 0;
        if (sting) _cooldown = 20;
        _building = events.Building ? 10 : Math.Max(0, _building - elapsed);

        if (cells == 0 && !events.Building)
        {
            _holding = 0;
            _quiet += elapsed;
            if (_quiet >= 2 && Current < Passage.Relief)
            {
                _building = 0;
                Current = Passage.Relief;
            }
            return sting;
        }

        _quiet = 0;
        var target = cells switch
        {
            >= 20 => Passage.Crisis,
            _ when _building > 0 => Passage.Building,
            >= 4 => Passage.Spread,
            _ => Passage.Spark
        };
        if (target < Current && Current < Passage.Relief)
        {
            _holding += elapsed;
            if (_holding < 3) return sting;
        }
        _holding = 0;
        Current = target;
        return sting;
    }

    internal void FinishRelief()
    {
        if (Current == Passage.Relief) Current = Passage.Silent;
    }
}

// Preserve a native fade or a later write from another mod. Never multiply
// the already attenuated level again on subsequent frames.
internal readonly record struct MusicLevel(float Original, float Applied)
{
    internal float Restore(float actual) => Math.Abs(actual - Applied) < .00001f ? Original : actual;

    internal MusicLevel Duck(float actual, float blend)
    {
        float original = Restore(actual);
        return new(original, original * (1 - blend));
    }
}
