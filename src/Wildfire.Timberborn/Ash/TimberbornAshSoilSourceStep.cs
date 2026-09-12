using Timberborn.Multithreading;

namespace Wildfire.Timberborn.Ash;

internal readonly record struct TimberbornAshSoilSource(int Column, float Strength);

/// <summary>Runs between native candidate calculation and native level equalization.</summary>
internal readonly struct TimberbornAshSoilSourceStep : IParallelizerSingleTask
{
    private readonly float[] _candidates, _previous;
    private readonly TimberbornAshSoilSource[] _sources;
    private readonly float _rate;

    internal TimberbornAshSoilSourceStep(float[] candidates, float[] previous,
        TimberbornAshSoilSource[] sources, float rate)
    {
        _candidates = candidates; _previous = previous; _sources = sources; _rate = rate;
    }

    public void Run()
    {
        foreach (var source in _sources)
        {
            // Native spread still reads last tick's candidates. Source growth uses the same rate,
            // never reduces stronger native contamination, and leaves decay to native tasks after removal.
            float contribution = Math.Min(source.Strength, _previous[source.Column] + _rate);
            _candidates[source.Column] = Math.Max(_candidates[source.Column], contribution);
        }
    }
}
