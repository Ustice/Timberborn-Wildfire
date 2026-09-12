using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private TimberbornNativeAshSoil? _nativeAshSoil;

    internal void RegisterNativeAshSoil(TimberbornNativeAshSoil source)
    {
        if (_nativeAshSoil is not null) throw new InvalidOperationException("Only one native ash soil source can be registered.");
        _nativeAshSoil = source;
    }

    internal void UnregisterNativeAshSoil(TimberbornNativeAshSoil source)
    {
        if (ReferenceEquals(_nativeAshSoil, source)) _nativeAshSoil = null;
    }

    private TimberbornTaintedAshSoilPoisoningSummary AshSoilSummary => !IsWildfireEnabled()
        ? TimberbornTaintedAshSoilPoisoningSummary.Empty
        : _nativeAshSoil?.Summary ?? _taintedAshSoilPoisoningService.LastSummary;

    internal IEnumerable<TimberbornAshFieldEntry> ReadTaintedAshSoilCandidates()
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || !IsWildfireEnabled()) yield break;
        foreach (var entry in _ashFieldService.Entries.Values)
            if (entry.Quality == WildfireAshQuality.Tainted && entry.Strength > 0) yield return entry;
    }
}
