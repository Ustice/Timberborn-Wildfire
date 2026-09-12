using System.Threading;

namespace Wildfire.Core;

/// <summary>A validated independent snapshot whose mutable arrays can be transferred exactly once.</summary>
public sealed class ValidatedFireSimSnapshot
{
    private FireSimSnapshot? _snapshot;

    private ValidatedFireSimSnapshot(FireSimSnapshot snapshot) =>
        _snapshot = FireSimSnapshotValidation.ValidateAndClone(snapshot);

    public static ValidatedFireSimSnapshot Create(FireSimSnapshot snapshot) => new(snapshot);

    // There is no getter or borrowed view: retaining this wrapper cannot retain access
    // to the transferred arrays. Reusing a consumed wrapper fails before publication.
    public FireSimSnapshot Take() => Interlocked.Exchange(ref _snapshot, null) ??
        throw new InvalidOperationException("Validated snapshot has already been transferred.");
}

/// <summary>Capture implementations may transfer their already validated independent copy.</summary>
public interface IFireSimValidatedSnapshotSimulator : IFireSimSnapshotSimulator
{
    ValidatedFireSimSnapshot CaptureValidatedSnapshot();
}
