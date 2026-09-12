using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// One native read and its final validation, held only inside a synchronous guarded
/// staging operation. The session must validate before publishing or dispatching.
/// </summary>
internal sealed record TimberbornOwnedLifecycleRead(TimberbornOwnedLifecycleObservation Observation, Action ValidateUnchanged)
{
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
