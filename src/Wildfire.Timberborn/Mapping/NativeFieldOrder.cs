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
        for (int i = 1; i < copy.Length; i++)
            if (id(copy[i - 1]).CompareTo(id(copy[i])) > 0)
            {
                Array.Sort(copy, (a, b) => id(a).CompareTo(id(b)));
                break;
            }
        return copy;
    }

    internal static TimberbornSurfaceSoilSample[] Soil(FireGrid grid, IEnumerable<TimberbornSurfaceSoilSample> samples)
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
        var result = new TimberbornSurfaceSoilSample[rows.Count];
        foreach (var sample in rows)
            result[offsets[sample.CellIndex / area]++] = sample;
        for (int i = 1; i < result.Length; i++)
            if (result[i - 1].CellIndex > result[i].CellIndex)
            {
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
