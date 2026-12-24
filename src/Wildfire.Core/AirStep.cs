namespace Wildfire.Core;

// Reuse the working set across steps. Only the accepted callbacks and
// their next states need to survive until a successful swap.
internal sealed class AirStep
{
    internal readonly HashSet<int> Used = new();
    internal readonly List<FireSimChange> Edits = new();
    internal int Space { get; private set; }

    internal void Begin(FireSimChange[] changes, int capacity)
    {
        Space = capacity - changes.Length;
        foreach (var change in changes)
        {
            if (change.MaterialHandoff is { } material)
                foreach (var request in material.Requests) Used.Add(request.CellIndex);
            else Used.Add(change.CellIndex);
        }
    }

    // Material handoffs and native inputs keep their positions at the
    // end of the upload. Never hand a backend the reusable edit list.
    internal FireSimChange[] PrependTo(FireSimChange[] changes, int cellCount)
    {
        if (Edits.Count == 0) return changes;
        int count = checked(Edits.Count + changes.Length);
        FireSimGpuProtocol.ValidateStepBufferCapacity(cellCount, count);
        var upload = new FireSimChange[count];
        Edits.CopyTo(upload);
        changes.CopyTo(upload, Edits.Count);
        return upload;
    }

    internal void Clear()
    {
        Used.Clear();
        Edits.Clear();
    }

    // Keep a whole spray or transfer, or release all of its edits.
    internal bool TryKeep(int start)
    {
        if (Edits.Count <= Space) return true;
        Edits.RemoveRange(start, Edits.Count - start);
        return false;
    }
}

internal sealed class AirReceipts
{
    private List<(Action<MistCurtain> Apply, MistCurtain Next)>? _mist;
    private List<(Action<FanDraft> Apply, FanDraft Next)>? _fans;

    internal void Accept(Action<MistCurtain> apply, MistCurtain next) =>
        (_mist ??= new()).Add((apply, next));

    internal void Accept(Action<FanDraft> apply, FanDraft next) =>
        (_fans ??= new()).Add((apply, next));

    internal void Commit()
    {
        if (_mist != null)
            foreach (var (apply, next) in _mist) apply(next);
        if (_fans != null)
            foreach (var (apply, next) in _fans) apply(next);
    }
}
