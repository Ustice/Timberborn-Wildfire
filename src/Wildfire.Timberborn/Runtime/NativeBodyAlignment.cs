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

    // The shared registry prefix also contains beavers and excluded blocks.
    // Only the uninterrupted sequence of material owners in native order
    // can enter the binding read. Guid order can be entirely different.
    internal static int CountLeadingBodies<TEntity, TBody>(ReadOnlySpan<TEntity> shared,
        int[] readOrder, TBody[] bodies, Func<TBody, TEntity> owner) where TEntity : class
    {
        int count = 0;
        foreach (var entity in shared)
        {
            if (count == readOrder.Length) break;
            if (ReferenceEquals(entity, owner(bodies[readOrder[count]]))) count++;
        }
        return count;
    }

    internal int Find<T>(int position, T[] previous, object entity, Func<T, object> owner)
    {
        if ((uint)position >= (uint)_order.Length) return -1;
        int limit = Math.Min(_next + Lookahead, _order.Length);
        for (int i = _next; i < limit; i++)
        {
            int slot = _order[i];
            if (!ReferenceEquals(owner(previous[slot]), entity)) continue;
            _next = i + 1;
            return slot;
        }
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
