using Timberborn.Common;

namespace Wildfire.Timberborn.Runtime;

// The native list often shifts by a few places after a harvest. Position
// is a search hint only. A replacement, even one reusing the Guid, must
// enter through the ordinary reader unless the exact reference is found.
internal sealed class NativeBodyAlignment
{
    private const int Lookahead = 6;
    private readonly int[] _order;
    private int _next;
    private int[]? _resolved;

    internal NativeBodyAlignment(int[] readOrder) => _order = readOrder;

    // Select old slots in strictly increasing native order. A departure
    // can leave a hole, but a replacement never inherits its binding.
    // Do not use Find's positional fallback here. Both workers need a
    // disjoint set and the current list includes non-material entities.
    internal static ReadOnlyMemory<int> SharedSlots<TEntity, TBody>(ReadOnlyList<TEntity> current,
        int[] readOrder, TBody[] previous, Func<TBody, object> owner) where TEntity : class
    {
        int[]? survivors = null;
        var cursor = new NativeBodyAlignment(readOrder);
        int count = 0;
        for (int i = 0; i < current.Count && cursor._next < readOrder.Length; i++)
        {
            int slot = cursor.FindNext(previous, current[i], owner);
            if (slot < 0) continue;
            // Arrivals and non-block changes often leave every owner in
            // order. Copy the permutation only after skipping an owner.
            if (slot != readOrder[count]) survivors ??= (int[])readOrder.Clone();
            if (survivors is not null) survivors[count] = slot;
            count++;
        }
        return (survivors ?? readOrder).AsMemory(0, count);
    }

    private int FindNext<T>(T[] previous, object entity, Func<T, object> owner)
    {
        int limit = Math.Min(_next + Lookahead, _order.Length);
        for (int i = _next; i < limit; i++)
        {
            int slot = _order[i];
            if (!ReferenceEquals(owner(previous[slot]), entity)) continue;
            _next = i + 1;
            return slot;
        }
        return -1;
    }

    internal int Find<T>(int position, T[] previous, object entity, Func<T, object> owner)
    {
        if ((uint)position >= (uint)_order.Length) return -1;
        int slot = FindNext(previous, entity, owner);
        if (slot >= 0) return slot;
        // If the list was rearranged, try the original position. A miss
        // can be a non-block entity. It must not advance the cursor.
        int original = _order[position];
        if (!ReferenceEquals(owner(previous[original]), entity)) return -1;
        _next = position + 1;
        return original;
    }

    // Only a successful live check records evidence. Zero denotes a miss.
    internal void Confirm(int position, int slot) =>
        (_resolved ??= new int[_order.Length])[position] = slot + 1;

    internal int ConfirmedSlot(int position) =>
        _resolved is not null && (uint)position < (uint)_resolved.Length ? _resolved[position] - 1 : -1;
}
