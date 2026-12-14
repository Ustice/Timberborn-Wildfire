#if WILDFIRE_QUIET_TRACE
using System.IO;

namespace Wildfire.Timberborn.Runtime;

// One disposable season, one settled thread. Never format or emit during a step.
public static class QuietDispatchTrace
{
    private static readonly (uint Tick, double Ms, long Update)[] Steps = new (uint, double, long)[4096];
    private static int _count;
    private static bool _pending;

    internal static void Measure(uint tick, double milliseconds)
    {
        if (_pending || _count == Steps.Length)
            throw new InvalidOperationException("Unexpected or excessive dispatch in frame trial.");
        Steps[_count] = (tick, milliseconds, 0);
        _pending = true;
    }

    internal static void Complete(uint? tick, long update)
    {
        if (!_pending || Steps[_count].Tick != tick)
            throw new InvalidOperationException("Unpaired frame trial dispatch.");
        Steps[_count++].Update = update;
        _pending = false;
    }

    public static void Finish(string path)
    {
        if (_pending) throw new InvalidOperationException("Incomplete frame trial dispatch.");
        using var output = new StreamWriter(path);
        output.WriteLine("tick\tupdate\telapsed_ms");
        for (int i = 0; i < _count; i++)
        {
            var step = Steps[i];
            output.WriteLine(FormattableString.Invariant($"{step.Tick}\t{step.Update}\t{step.Ms:F3}"));
        }
    }
}
#endif
