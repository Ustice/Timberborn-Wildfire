#if WILDFIRE_QUIET_TRACE
using System.IO;

namespace Wildfire.Timberborn.Runtime;

// One disposable season, one settled thread. Never format or emit during a step.
public sealed class QuietDispatchTrace
{
    private readonly (uint Tick, double Ms, long Update)[] _steps = new (uint, double, long)[4096];
    private int _count;
    private bool _pending;

    // A standalone fire system has no matching game update. Only the season
    // observer can start a recording, before the first simulation tick.
    internal static QuietDispatchTrace? Active { get; private set; }

    private QuietDispatchTrace() { }

    public static QuietDispatchTrace Start()
    {
        if (Active is not null) throw new InvalidOperationException("A frame trial is already active.");
        Active = new QuietDispatchTrace();
        return Active;
    }

    internal void Measure(uint tick, double milliseconds)
    {
        if (_pending || _count == _steps.Length)
            throw new InvalidOperationException("Unexpected or excessive dispatch in frame trial.");
        _steps[_count] = (tick, milliseconds, 0);
        _pending = true;
    }

    internal void Complete(uint? tick, long update)
    {
        if (!_pending || _steps[_count].Tick != tick)
            throw new InvalidOperationException("Unpaired frame trial dispatch.");
        _steps[_count++].Update = update;
        _pending = false;
    }

    public void Finish(string path)
    {
        if (!ReferenceEquals(this, Active)) throw new InvalidOperationException("Inactive frame trial.");
        if (_pending) throw new InvalidOperationException("Incomplete frame trial dispatch.");
        using (var output = new StreamWriter(path)) Write(output);
        Active = null;
    }

    private void Write(TextWriter output)
    {
        output.WriteLine("tick\tupdate\telapsed_ms");
        for (int i = 0; i < _count; i++)
        {
            var step = _steps[i];
            output.WriteLine(FormattableString.Invariant($"{step.Tick}\t{step.Update}\t{step.Ms:F3}"));
        }
    }
}
#endif
