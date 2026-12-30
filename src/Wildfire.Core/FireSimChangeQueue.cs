namespace Wildfire.Core;

public sealed class FireSimChangeQueue
{
    private readonly List<FireSimChange> _changes = new();
    private int _generation;

    public int Count => _changes.Count;

    internal FireSimChange[] CapturePending() => _changes.ToArray();

    internal bool HasAshWrites()
    {
        foreach (var change in _changes)
            if (change.WritesAsh()) return true;
        return false;
    }

    public void Add(FireSimChange change)
    {
        _changes.Add(change);
    }

    public Batch PrepareBatch(int cellCount, int uploadCapacity)
    {
        if (cellCount <= 0 || uploadCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(uploadCapacity), "Grid and upload capacities must be positive.");
        }

        // Even invalid commands beyond the upload limit belong to this batch.
        int ignored = 0;
        for (int i = 0; i < _changes.Count; i++)
            if ((uint)_changes[i].CellIndex >= (uint)cellCount) ignored++;

        int count = Math.Min(_changes.Count - ignored, uploadCapacity);
        var upload = count == 0 ? Array.Empty<FireSimChange>() : CopyUpload(count, cellCount, ignored);
        return new Batch(this, upload, cellCount, ignored);
    }

    private FireSimChange[] CopyUpload(int count, int cellCount, int ignored)
    {
        var upload = new FireSimChange[count];
        if (ignored == 0)
        {
            _changes.CopyTo(0, upload, 0, count);
            return upload;
        }

        for (int i = 0, next = 0; next < count; i++)
        {
            var change = _changes[i];
            if ((uint)change.CellIndex < (uint)cellCount) upload[next++] = change;
        }
        return upload;
    }

    // A failed upload/dispatch leaves the batch queued; commit only after external changes were applied.
    public void Consume(Batch batch)
    {
        if (batch.Owner != this || batch.Generation != _generation)
        {
            throw new InvalidOperationException("The change batch is stale or belongs to another queue.");
        }

        // Usually one prefix was uploaded. Only a mixture of invalid commands
        // and valid overflow needs compaction. Never inspect later additions.
        int consumed = batch.Changes.Length + batch.IgnoredCount;
        int kept = batch.IgnoredCount != 0 && consumed < batch.QueuedCount ? KeepOverflow(batch) : 0;
        _changes.RemoveRange(kept, consumed);
        _generation++;
    }

    private int KeepOverflow(Batch batch)
    {
        int skip = batch.Changes.Length;
        int kept = 0;
        for (int i = 0; i < batch.QueuedCount; i++)
        {
            var change = _changes[i];
            if ((uint)change.CellIndex >= (uint)batch.CellCount) continue;
            if (skip > 0) skip--;
            else _changes[kept++] = change;
        }
        return kept;
    }

    public sealed class Batch
    {
        internal Batch(FireSimChangeQueue owner, FireSimChange[] changes, int cellCount, int ignoredCount)
        {
            Owner = owner;
            Generation = owner._generation;
            Changes = changes;
            QueuedCount = owner.Count;
            CellCount = cellCount;
            IgnoredCount = ignoredCount;
        }

        internal FireSimChangeQueue Owner { get; }
        internal int Generation { get; }
        internal int QueuedCount { get; }
        internal int CellCount { get; }
        public FireSimChange[] Changes { get; }
        public int IgnoredCount { get; }
    }
}
