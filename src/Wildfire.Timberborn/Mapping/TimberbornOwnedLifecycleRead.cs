using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

internal delegate TimberbornOwnedLifecycleRead NativeLifecycleReader(
    FireGrid grid, IReadOnlyList<Guid> historicalIds, TimberbornFloodContact? preview);

/// <summary>
/// One native read and its final validation, held only inside a synchronous guarded
/// staging operation. The session must validate before publishing or dispatching.
/// </summary>
internal sealed record TimberbornOwnedLifecycleRead(TimberbornOwnedLifecycleObservation Observation, Action ValidateUnchanged)
{
    // Valid only for the sealed compute adapter's synchronous, callback-free plan
    // on a freshly matched projection. Never used during a save or handoff execution.
    internal Action? FinishPurePlan { get; init; }

    // Portable sources retain their complete second observation. Native sources can
    // recheck the captured references and facts without reconstructing every body.
    internal static TimberbornOwnedLifecycleRead CaptureRepeated(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> capture,
        FireGrid grid, IReadOnlyList<Guid> ids)
    {
        var observed = capture(grid, ids) ?? throw new InvalidOperationException("No complete native lifecycle observation returned.");
        return new(observed, () =>
        {
            var final = capture(grid, ids) ?? throw new InvalidOperationException("No final native lifecycle observation returned.");
            if (!observed.SameReadings(final)) throw new ArgumentException("Native membership changed during lifecycle planning.");
        });
    }
}
