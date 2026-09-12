using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal IEnumerable<TimberbornAshFieldEntry> ReadTaintedAshSoilCandidates()
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || !IsWildfireEnabled()) yield break;
        foreach (var entry in _ashFieldService.Entries.Values)
            if (entry.Quality == WildfireAshQuality.Tainted && entry.Strength > 0) yield return entry;
    }
}
