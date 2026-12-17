namespace Wildfire.Timberborn.Runtime;

// Many callbacks, one consumer. Only copy stable keys here. The consumer
// decides when the source is settled and how to recover from a failed read.
internal sealed class ChangeInbox<TKey> where TKey : struct
{
    private readonly HashSet<TKey> _pending = new();

    internal void Notify(TKey key)
    {
        lock (_pending) _pending.Add(key);
    }

    internal TKey[] Drain()
    {
        lock (_pending)
        {
            if (_pending.Count == 0) return Array.Empty<TKey>();
            var changes = _pending.ToArray();
            _pending.Clear();
            return changes;
        }
    }
}
