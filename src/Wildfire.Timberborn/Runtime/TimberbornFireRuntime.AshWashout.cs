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

    internal void RecordAshWashout(FireSimAshWashoutReceipt receipt, int candidates)
    {
        bool removed = receipt.Removed > 0;
        bool tainted = receipt.Contamination > 0;
        _ashWaterWashoutSummary = new(candidates, removed && !tainted ? 1 : 0, removed && tainted ? 1 : 0,
            removed && tainted ? 1 : 0, removed && tainted ? 1 : 0, removed ? 0 : 1);
    }
}
