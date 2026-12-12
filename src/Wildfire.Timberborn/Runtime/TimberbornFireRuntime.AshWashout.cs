using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly TimberbornNativeBoundaryFireUpdates _nativeBoundaryUpdates = new();

    internal void FlushNativeBoundaryFireUpdates()
    {
        if (InitializationState == TimberbornRuntimeInitializationState.Ready)
            _nativeBoundaryUpdates.Flush(DispatchFireUpdate);
    }

    internal IEnumerable<FireSimAshWashoutInput> ReadAshWashoutCandidates()
    {
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || !IsWildfireEnabled()) yield break;
        foreach (var entry in _ashFieldService.Entries.Values)
            if (entry.Strength > 0 && !entry.IsActiveSource)
                yield return new(entry.CellIndex, StrengthToAshUnits(entry.Strength));
    }

    internal void RecordAshWashout(TimberbornAshWaterWashoutSummary summary) => _ashWaterWashoutSummary = summary;

    internal void PublishRunoff(int cell, string message)
    {
        _playerFireAlerts.SendLocationWarning(cell, message);
        _logSink.Info($"wildfire_timberborn_ash_runoff_warning cell_index={cell}");
    }
}
