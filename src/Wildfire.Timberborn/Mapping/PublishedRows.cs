using System.Collections;
using System.Collections.ObjectModel;

namespace Wildfire.Timberborn.Mapping;

// The publisher transfers its private array. Other callers see a read-only
// collection, including through SyncRoot, which normally exposes the array.
internal class PublishedRows<T> : ReadOnlyCollection<T>, ICollection
{
    internal PublishedRows(T[] rows) : base(rows) { }
    object ICollection.SyncRoot => this;

    internal ReadOnlySpan<T> Rows => (T[])Items;
}

// The registry publishes a new list whenever it assigns another slot.
// Independently supplied bindings must still inspect their current rows.
internal sealed class PublishedSlots : PublishedRows<TimberbornMaterialSlotBinding>
{
    private readonly bool _hasNewGeneration;

    internal PublishedSlots(TimberbornMaterialSlotBinding[] slots) : base(slots) =>
        _hasNewGeneration = Array.Exists(slots, static slot => slot.MaterialGeneration != 0);

    internal static bool HasNewGeneration(IReadOnlyList<TimberbornMaterialSlotBinding> slots)
    {
        if (slots is PublishedSlots published)
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (published._hasNewGeneration != slots.Any(slot => slot.MaterialGeneration != 0))
                throw new InvalidOperationException("Published material generations changed.");
#endif
            return published._hasNewGeneration;
        }
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].MaterialGeneration != 0) return true;
        return false;
    }
}
