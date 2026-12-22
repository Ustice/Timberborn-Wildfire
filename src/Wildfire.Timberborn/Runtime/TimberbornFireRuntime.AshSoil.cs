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

    internal IReadOnlyList<TimberbornTaintedAshSoilPoisoningCandidate> ReadTaintedAshSoilCandidates() =>
        InitializationState == TimberbornRuntimeInitializationState.Ready && IsWildfireEnabled()
            ? _ashFieldService.SoilCandidates
            : Array.Empty<TimberbornTaintedAshSoilPoisoningCandidate>();
}
