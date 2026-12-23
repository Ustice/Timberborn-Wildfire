namespace Wildfire.Timberborn.Fertilizer;

internal enum FertilizerProgress { Pending, Delivering, Detour, Blocked }

/// <summary>Field marks survive deliveries. Legacy orders finish after one trip. Claims are transient.</summary>
internal sealed class FertilizerOrders
{
    internal sealed class Order
    {
        internal bool Maintained;
        internal Lease? Claim;
        internal FertilizerProgress Progress;
    }

    private readonly Dictionary<int, Order> _pending = new();
    private int[]? _cells;
    internal long Revision { get; private set; }
    internal IReadOnlyList<int> Cells => _cells ??= _pending.Keys.OrderBy(cell => cell).ToArray();
    internal bool Maintained(int cell) => _pending.TryGetValue(cell, out var order) && order.Maintained;

    // A failed approach must leave the next turn to normal sowing. A visit
    // to the growing plant can still claim this order after planting.
    internal bool MayPairWithPlanting(int cell) =>
        _pending.TryGetValue(cell, out var order) && order.Maintained && order.Progress != FertilizerProgress.Blocked;

    internal byte Limit(int cell) => Maintained(cell) ? (byte)1 : (byte)3;
    internal int Count => _pending.Count;
    internal FertilizerProgress? Progress(int cell) => _pending.GetValueOrDefault(cell)?.Progress;
    internal bool Contains(int cell) => _pending.ContainsKey(cell);
    // Older saves omitted the destination. Only an unambiguous order is
    // eligible for immediate recovery. Otherwise leave normal arbitration in charge.
    internal int? ResumeCell(int? saved) => saved is int cell
        ? Contains(cell) ? cell : null
        : Count == 1 ? _pending.Keys.Single() : null;

    internal void Add(int cell, bool maintain = false)
    {
        if (cell < 0) throw new ArgumentOutOfRangeException(nameof(cell));
        if (_pending.TryGetValue(cell, out var order))
        {
            if (!maintain || order.Maintained) return;
            order.Maintained = true;
        }
        else _pending.Add(cell, new Order { Maintained = maintain });
        // Converting a legacy order changes the visible area even at the same count.
        MarksChanged();
    }
    internal void Remove(int cell)
    {
        if (_pending.Remove(cell)) MarksChanged();
    }
    private void MarksChanged()
    {
        _cells = null;
        Revision++;
    }
    internal Lease? TryClaim(int cell)
    {
        if (!_pending.TryGetValue(cell, out var order) || order.Claim is not null) return null;
        return order.Claim = new(this, cell, order);
    }

    // Save files identify a destination by cell. Once the orders have loaded,
    // follow that exact mark until the worker can compete for its claim.
    internal sealed class SavedDestination
    {
        private readonly int _cell;
        private FertilizerOrders? _owner;
        private Order? _original;

        internal SavedDestination(int cell) => _cell = cell;
        internal void Bind(FertilizerOrders orders)
        {
            if (_owner is not null) return;
            _owner = orders;
            _original = orders._pending.GetValueOrDefault(_cell);
        }

        internal int Cell => _owner is null || _owner.IsCurrent(_cell, _original) ? _cell : -1;
    }

    private bool IsCurrent(int cell, Order? original) =>
        original is not null && ReferenceEquals(_pending.GetValueOrDefault(cell), original);

    internal sealed class Lease : IDisposable
    {
        private readonly FertilizerOrders _owner;
        private readonly int _cell;
        private readonly Order _identity;
        private bool _released;
        internal Lease(FertilizerOrders owner, int cell, Order identity) => (_owner, _cell, _identity) = (owner, cell, identity);
        internal byte Limit => _owner.Limit(_cell);
        internal bool IsCurrent => !_released && _owner.IsCurrent(_cell, _identity) &&
            ReferenceEquals(_identity.Claim, this);
        internal void Report(FertilizerProgress progress)
        {
            if (IsCurrent) _identity.Progress = progress;
        }
        internal void Complete()
        {
            if (!IsCurrent) throw new InvalidOperationException("Fertilizer designation changed before its accepted receipt.");
            if (!_identity.Maintained) _owner.Remove(_cell);
            Dispose();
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
