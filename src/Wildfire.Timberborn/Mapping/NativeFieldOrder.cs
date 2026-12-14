using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Native reads visit map tiles in row order. Water usually arrives in canonical order.
/// Soil visits the same tiles at several heights, so group by layer while retaining
/// tile order. Callers outside the native reader may supply any ordering.
/// </summary>
internal static class NativeFieldOrder
{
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

        var tail = copy.AsSpan(split).ToArray();
        int left = split - 1;
        int right = tail.Length - 1;
        for (int i = copy.Length - 1; right >= 0; i--)
            copy[i] = left >= 0 && id(copy[left]).CompareTo(id(tail[right])) > 0
                ? copy[left--] : tail[right--];
        return copy;
    }

    internal static TimberbornSurfaceSoilSample[] Soil(FireGrid grid, IEnumerable<TimberbornSurfaceSoilSample> samples,
        TimberbornSurfaceSoilSample[]? previous)
    {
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
        // Each canonical destination is visited once. Until the first
        // mismatch the old array is also the exact prefix of the new read.
        var result = previous?.Length == rows.Count ? previous : new TimberbornSurfaceSoilSample[rows.Count];
        foreach (var sample in rows)
        {
            int index = offsets[sample.CellIndex / area]++;
            if (ReferenceEquals(result, previous))
            {
                if (Same(result[index], sample)) continue;
                result = (TimberbornSurfaceSoilSample[])result.Clone();
            }
            result[index] = sample;
        }
        if (ReferenceEquals(result, previous)) return result;
        for (int i = 1; i < result.Length; i++)
            if (result[i - 1].CellIndex > result[i].CellIndex)
            {
                Array.Sort(result, static (a, b) => a.CellIndex.CompareTo(b.CellIndex));
                break;
            }
        return result;
    }

    internal static TimberbornWaterColumnSample[] Water(IEnumerable<TimberbornWaterColumnSample> columns,
        TimberbornWaterColumnSample[]? previous)
    {
        if (columns is List<TimberbornWaterColumnSample> rows && previous?.Length == rows.Count)
        {
            int i = 0;
            while (i < rows.Count && Same(previous[i], rows[i])) i++;
            if (i == rows.Count) return previous;
        }
        var result = columns.ToArray();
        for (int i = 1; i < result.Length; i++)
            if (Compare(result[i - 1], result[i]) > 0)
            {
                Array.Sort(result, Compare);
                break;
            }
        return result;
    }

    // Preserve even signed zero in the raw observations. A quantized
    // material match alone cannot stand in for the actual water or soil.
    private static bool Same(float a, float b) =>
        BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static bool Same(TimberbornSurfaceSoilSample a, TimberbornSurfaceSoilSample b) =>
        a.CellIndex == b.CellIndex && Same(a.Moisture, b.Moisture) && Same(a.Contamination, b.Contamination) &&
        a.IsMoist == b.IsMoist && a.IsContaminated == b.IsContaminated;

    private static bool Same(TimberbornWaterColumnSample a, TimberbornWaterColumnSample b) =>
        a.X == b.X && a.Y == b.Y && a.Floor == b.Floor && a.Ceiling == b.Ceiling &&
        Same(a.Depth, b.Depth) && Same(a.Contamination, b.Contamination) && Same(a.Overflow, b.Overflow);

    private static int Compare(TimberbornWaterColumnSample a, TimberbornWaterColumnSample b)
    {
        if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
        if (a.X != b.X) return a.X.CompareTo(b.X);
        return a.Floor.CompareTo(b.Floor);
    }
}
