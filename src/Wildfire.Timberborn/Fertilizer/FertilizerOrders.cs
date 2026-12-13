namespace Wildfire.Timberborn.Fertilizer;

internal enum FertilizerProgress { Pending, Delivering, Detour, Blocked }

/// <summary>One explicit application per marked cell. Claims are transient; pending work survives reload.</summary>
internal sealed class FertilizerOrders
{
    internal sealed class Order
    {
        internal Lease? Claim;
        internal FertilizerProgress Progress;
    }

    private readonly Dictionary<int, Order> _pending = new();
    internal IEnumerable<int> Cells => _pending.Keys.OrderBy(cell => cell).ToArray();
    internal int Count => _pending.Count;
    internal FertilizerProgress? Progress(int cell) => _pending.GetValueOrDefault(cell)?.Progress;
    internal bool Contains(int cell) => _pending.ContainsKey(cell);
    // Older saves omitted the destination. Only an unambiguous order is
    // eligible for immediate recovery. Otherwise leave normal arbitration in charge.
    internal int? ResumeCell(int? saved) => saved is int cell
        ? Contains(cell) ? cell : null
        : Count == 1 ? _pending.Keys.Single() : null;

    internal void Add(int cell)
    {
        if (cell < 0) throw new ArgumentOutOfRangeException(nameof(cell));
        _pending.TryAdd(cell, new());
    }
    internal void Remove(int cell) => _pending.Remove(cell);
    internal Lease? TryClaim(int cell)
    {
        if (!_pending.TryGetValue(cell, out var order) || order.Claim is not null) return null;
        return order.Claim = new(this, cell, order);
    }

    internal sealed class Lease : IDisposable
    {
        private readonly FertilizerOrders _owner;
        private readonly int _cell;
        private readonly Order _identity;
        private bool _released;
        internal Lease(FertilizerOrders owner, int cell, Order identity) => (_owner, _cell, _identity) = (owner, cell, identity);
        internal bool IsCurrent => !_released && _owner._pending.TryGetValue(_cell, out var order) &&
            ReferenceEquals(order, _identity) && ReferenceEquals(order.Claim, this);
        internal void Report(FertilizerProgress progress)
        {
            if (IsCurrent) _identity.Progress = progress;
        }
        internal void Complete()
        {
            if (!IsCurrent) throw new InvalidOperationException("Fertilizer designation changed before its accepted receipt.");
            _owner.Remove(_cell);
            _released = true;
        }
        public void Dispose()
        {
            if (IsCurrent)
            {
                _identity.Claim = null;
                // The last failed attempt remains useful until a new trip starts.
                if (_identity.Progress != FertilizerProgress.Blocked)
                    _identity.Progress = FertilizerProgress.Pending;
            }
            _released = true;
        }
    }
}
