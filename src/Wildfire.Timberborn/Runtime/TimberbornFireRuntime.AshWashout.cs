using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly TimberbornNativeBoundaryFireUpdates _nativeBoundaryUpdates = new();

    internal IReadOnlyList<FireSimAshWashoutInput> ReadAshWashoutCandidates() =>
        InitializationState == TimberbornRuntimeInitializationState.Ready && IsWildfireEnabled()
            ? _ashFieldService.WashoutCandidates
            : Array.Empty<FireSimAshWashoutInput>();

    internal void RecordAshWashout(TimberbornAshWaterWashoutSummary summary) => _ashWaterWashoutSummary = summary;

    internal void PublishRunoff(int cell, string message)
    {
        _playerFireAlerts.SendLocationWarning(cell, message);
        _logSink.Info($"wildfire_timberborn_ash_runoff_warning cell_index={cell}");
    }
}
