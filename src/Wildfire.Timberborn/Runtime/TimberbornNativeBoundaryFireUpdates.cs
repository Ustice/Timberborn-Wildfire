namespace Wildfire.Timberborn.Runtime;

/// <summary>Move elapsed frame time to a native boundary without adding time or synthesizing fire steps.</summary>
internal sealed class TimberbornNativeBoundaryFireUpdates
{
    private TimberbornFireUpdate? _pending;

    internal void Update(TimberbornFireUpdate update, bool waitForNativeBoundary, Action<TimberbornFireUpdate> dispatch)
    {
        if (_pending is { } pending)
        {
            if (pending.GameUpdateId == update.GameUpdateId) return;
            update = new(update.GameUpdateId, pending.Elapsed + update.Elapsed);
        }
        _pending = waitForNativeBoundary ? update : null;
        if (!waitForNativeBoundary) dispatch(update);
    }

    internal void Flush(Action<TimberbornFireUpdate> dispatch)
    {
        if (_pending is not { } update) return;
        _pending = null;
        dispatch(update);
    }

    internal void Clear() => _pending = null;
}
