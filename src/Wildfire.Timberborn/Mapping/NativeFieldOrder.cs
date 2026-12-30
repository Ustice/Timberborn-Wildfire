using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Native reads visit map tiles in row order. Water usually arrives in canonical order.
/// Soil visits the same tiles at several heights, so group by layer while retaining
/// tile order. Callers outside the native reader may supply any ordering.
/// </summary>
internal static class NativeFieldOrder
{
    // Owner, progress and lifecycle snapshots guarantee unique Guid order.
    internal static T? Find<T>(IReadOnlyList<T> rows, Guid id, Func<T, Guid> key) where T : class
    {
        int index = IndexOf(rows, id, key);
        return index >= 0 ? rows[index] : null;
    }

    internal static int IndexOf<T>(IReadOnlyList<T> rows, Guid id, Func<T, Guid> key)
    {
        int low = 0, high = rows.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var row = rows[middle];
            int order = key(row).CompareTo(id);
            if (order == 0) return middle;
            if (order < 0) low = middle + 1;
            else high = middle - 1;
        }
        return -1;
    }

    // History is already canonical. Copy each unchanged run once, searching
    // only the unconsumed suffix for the next arrival. A retirement may
    // replace a row in the result, so even an empty insertion gets a copy.
    internal static T[] InsertUnique<T>(T[] history, IReadOnlyList<T> arrivals, Func<T, Guid> key)
    {
        var result = new T[history.Length + arrivals.Count];
        var comparer = Comparer<T>.Create((a, b) => key(a).CompareTo(key(b)));
        int start = 0;
        for (int i = 0; i < arrivals.Count; i++)
        {
            var arrival = arrivals[i];
            if (i != 0 && comparer.Compare(arrivals[i - 1], arrival) >= 0)
                throw new ArgumentException("Native arrivals must be unique and in identity order.");
            int match = Array.BinarySearch(history, start, history.Length - start, arrival, comparer);
            if (match >= 0) throw new ArgumentException("A native arrival cannot reuse a historical identity.");
            int end = ~match;
            Array.Copy(history, start, result, start + i, end - start);
            result[end + i] = arrival;
            start = end;
        }
        Array.Copy(history, start, result, start + arrivals.Count, history.Length - start);
        return result;
    }

    // Capture already sorts the bindings once. The model still owns a private
    // copy and accepts unordered data from independent callers.
    internal static T[] ByIdentity<T>(IEnumerable<T> source, Func<T, Guid> id)
    {
        var copy = source.ToArray();
        int split = 1;
        while (split < copy.Length && id(copy[split - 1]).CompareTo(id(copy[split])) <= 0) split++;
        if (split >= copy.Length) return copy;

        // New owners are appended in Guid order to the existing sorted history.
        // Merge that suffix backwards. Independent callers may supply any order.
        for (int i = split + 1; i < copy.Length; i++)
            if (id(copy[i - 1]).CompareTo(id(copy[i])) > 0)
            {
                Array.Sort(copy, (a, b) => id(a).CompareTo(id(b)));
                return copy;
            }

        Merge(copy, split, (a, b) => id(a).CompareTo(id(b)));
        return copy;
    }

    private static void Merge<T>(T[] copy, int split, Comparison<T> compare)
    {
        var tail = copy.AsSpan(split).ToArray();
        int left = split - 1;
        int right = tail.Length - 1;
        for (int i = copy.Length - 1; right >= 0; i--)
            copy[i] = left >= 0 && compare(copy[left], tail[right]) > 0
                ? copy[left--] : tail[right--];
    }

    // Only the destination of each surface is needed. Scatter the readings
    // directly into the capture, without sorting a second map of samples.
    internal static int[] SoilSlots(FireGrid grid, List<TimberbornSurfaceSoilSample> rows)
    {
        if (rows.Count < grid.Depth) return SortByCell(rows);

        int area = grid.Width * grid.Height;
        var layers = new (int Last, int Offset)[grid.Depth];
        foreach (var sample in rows)
        {
            int cell = sample.CellIndex;
            if ((uint)cell >= (uint)grid.CellCount)
                throw new ArgumentOutOfRangeException(nameof(sample.CellIndex));
            ref var layer = ref layers[cell / area];
            if (cell < layer.Last) return SortByCell(rows);
            layer.Last = cell;
            layer.Offset++;
        }
        int sum = 0;
        for (int z = 0; z < layers.Length; z++)
        {
            int count = layers[z].Offset;
            layers[z].Offset = sum;
            sum += count;
        }
        var slots = new int[rows.Count];
        for (int i = 0; i < rows.Count; i++)
            slots[i] = layers[rows[i].CellIndex / area].Offset++;
        return slots;
    }

    private static int[] SortByCell(List<TimberbornSurfaceSoilSample> rows)
    {
        var slots = new int[rows.Count];
        int slot = 0;
        foreach (int index in Enumerable.Range(0, rows.Count).OrderBy(i => rows[i].CellIndex))
            slots[index] = slot++;
        return slots;
    }

    // Borrow an ordered native list for one synchronous read. Never sort
    // the caller's buffer or retain it in a snapshot.
    internal static List<TimberbornWaterColumnSample> Water(IEnumerable<TimberbornWaterColumnSample> columns)
    {
        var rows = columns as List<TimberbornWaterColumnSample> ?? columns.ToList();
        for (int i = 1; i < rows.Count; i++)
        {
            if (Compare(rows[i - 1], rows[i]) <= 0) continue;
            if (ReferenceEquals(rows, columns)) rows = new(rows);
            rows.Sort(Compare);
            break;
        }
        return rows;
    }

    private static int Compare(TimberbornWaterColumnSample a, TimberbornWaterColumnSample b)
    {
        if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
        if (a.X != b.X) return a.X.CompareTo(b.X);
        return a.Floor.CompareTo(b.Floor);
    }
}
