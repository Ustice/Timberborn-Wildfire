namespace Wildfire.Timberborn.Runtime;

// Native reads follow the entity list. Material plans use Guid order.
// A shifted position changes this permutation, never the body evidence.
internal sealed class NativeBodyOrder
{
    internal int[] ReadOrder { get; }
    internal int[] NativePositions { get; }

    private NativeBodyOrder(int count)
    {
        ReadOrder = new int[count];
        NativePositions = new int[count];
    }

    internal static (T[], NativeBodyOrder) Sort<T>(List<T> rows, Comparison<T> compare)
    {
        var order = new NativeBodyOrder(rows.Count);
        var ordered = rows.ToArray();
        for (int i = 0; i < rows.Count; i++) order.NativePositions[i] = i;
        Array.Sort(ordered, order.NativePositions, Comparer<T>.Create(compare));
        order.IndexSlots();
        return (ordered, order);
    }

    // Inventory or harvest state can change without moving any owner.
    // Reuse only the permutation. Every row still comes from this capture.
    internal (T[], NativeBodyOrder) Rebuild<T>(List<T> rows, T[] previous,
        NativeBodyAlignment? alignment, Comparison<T> compare)
    {
        var order = this;
        if (!SameOwners(rows, previous, compare))
        {
            if (alignment is null) return Sort(rows, compare);
            order = new NativeBodyOrder(rows.Count);
            order.PlaceSurvivors(rows, alignment, compare);
            order.IndexSlots();
        }
        var ordered = new T[rows.Count];
        for (int i = 0; i < ordered.Length; i++) ordered[i] = rows[order.NativePositions[i]];
        return (ordered, order);
    }

    private bool SameOwners<T>(List<T> rows, T[] previous, Comparison<T> compare)
    {
        if (rows.Count != previous.Length) return false;
        for (int i = 0; i < rows.Count; i++)
            if (compare(rows[i], previous[ReadOrder[i]]) != 0) return false;
        return true;
    }

    private void IndexSlots()
    {
        for (int i = 0; i < NativePositions.Length; i++) ReadOrder[NativePositions[i]] = i;
    }

    private void PlaceSurvivors<T>(List<T> rows, NativeBodyAlignment alignment, Comparison<T> compare)
    {
        var positions = NativePositions;
        // ReadOrder is scratch space until the permutation is complete.
        var arrivals = ReadOrder;
        int count = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            int slot = alignment.ConfirmedSlot(i);
            if ((uint)slot >= (uint)positions.Length)
            {
                arrivals[count++] = i;
                continue;
            }
            if (positions[slot] != 0) throw new InvalidOperationException("Duplicate confirmed native owner.");
            positions[slot] = i + 1;
        }

        // Compact holes left by departed owners. Sort and merge only
        // unconfirmed rows and any old slots beyond the new length.
        int retained = 0;
        foreach (int entry in positions)
            if (entry != 0) positions[retained++] = entry - 1;
        if (count == 0) return;

        var byOwner = Comparer<int>.Create((a, b) => compare(rows[a], rows[b]));
        if (count > 1) Array.Sort(arrivals, 0, count, byOwner);

        // Insert largest first. Each sorted run moves once, leaving a gap
        // for the current arrival and all the smaller ones still to come.
        for (; count > 0; count--)
        {
            int arrival = arrivals[count - 1];
            if (retained > 0 && byOwner.Compare(positions[retained - 1], arrival) > 0)
            {
                int found = Array.BinarySearch(positions, 0, retained - 1, arrival, byOwner);
                int start = found < 0 ? ~found : found;
                Array.Copy(positions, start, positions, start + count, retained - start);
                retained = start;
            }
            positions[retained + count - 1] = arrival;
        }
    }
}
