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

    internal static int IndexOf<T>(IReadOnlyList<T> rows, Guid id, Func<T, Guid> key) where T : class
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

    // A harvest can change native list positions even for surviving owners.
    // The previous snapshot is in Guid order, with a permutation of its native
    // indices. Visit each surviving position once, always taking the new row.
    internal static T[] FromNativeOrder<T>(List<T> rows, T[]? previous, Func<T, int> nativeIndex, Comparison<T> compare)
    {
        var result = new T[rows.Count];
        int retained = 0, moved = rows.Count;
        if (previous is null) rows.CopyTo(result);
        else
        {
            // Pack unchanged keys at the front and displaced rows at the back.
            foreach (var old in previous)
            {
                int index = nativeIndex(old);
                if (index >= rows.Count) continue;
                var current = rows[index];
                if (compare(current, old) == 0) result[retained++] = current;
                else result[--moved] = current;
            }
            for (int i = previous.Length; i < rows.Count; i++) result[--moved] = rows[i];
            if (moved != retained) throw new InvalidOperationException("Invalid native owner permutation.");
        }
        if (retained == result.Length) return result;
        if (retained == 0) Array.Sort(result, compare);
        else
        {
            Array.Sort(result, retained, result.Length - retained, Comparer<T>.Create(compare));
            Merge(result, retained, compare);
        }
        return result;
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

    internal static TimberbornSurfaceSoilSample[] Soil(FireGrid grid, IEnumerable<TimberbornSurfaceSoilSample> samples,
        out int[]? slots)
    {
        slots = null;
        if (samples is not List<TimberbornSurfaceSoilSample> rows || rows.Count < grid.Depth)
            return samples.OrderBy(sample => sample.CellIndex).ToArray();

        int area = grid.Width * grid.Height;
        var offsets = new int[grid.Depth];
        foreach (var sample in rows)
        {
            if ((uint)sample.CellIndex >= (uint)grid.CellCount)
                throw new ArgumentOutOfRangeException(nameof(sample.CellIndex));
            offsets[sample.CellIndex / area]++;
        }
        int sum = 0;
        for (int z = 0; z < offsets.Length; z++)
        {
            int count = offsets[z];
            offsets[z] = sum;
            sum += count;
        }
        var result = new TimberbornSurfaceSoilSample[rows.Count];
        // The scatter already knows where each native surface belongs.
        // Keep this permutation instead of looking up every row again.
        slots = new int[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            var sample = rows[i];
            int slot = offsets[sample.CellIndex / area]++;
            slots[i] = slot;
            result[slot] = sample;
        }
        for (int i = 1; i < result.Length; i++)
            if (result[i - 1].CellIndex > result[i].CellIndex)
            {
                slots = null;
                Array.Sort(result, static (a, b) => a.CellIndex.CompareTo(b.CellIndex));
                break;
            }
        return result;
    }

    internal static TimberbornWaterColumnSample[] Water(IEnumerable<TimberbornWaterColumnSample> columns)
    {
        var result = columns.ToArray();
        for (int i = 1; i < result.Length; i++)
            if (Compare(result[i - 1], result[i]) > 0)
            {
                Array.Sort(result, Compare);
                break;
            }
        return result;
    }

    private static int Compare(TimberbornWaterColumnSample a, TimberbornWaterColumnSample b)
    {
        if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
        if (a.X != b.X) return a.X.CompareTo(b.X);
        return a.Floor.CompareTo(b.Floor);
    }
}
