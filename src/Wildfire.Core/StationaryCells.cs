using System.Collections;
using System.Runtime.InteropServices;

namespace Wildfire.Core;

// An independent, immutable observation of a proven zero-heat, zero-flame
// field. A retained view must survive later writes to the simulator workspace.
internal sealed class StationaryCells : IReadOnlyList<ushort>
{
    private const int PageSize = 4096;
    private readonly ushort[][] _pages;
    public int Count { get; }
    public ushort this[int index] => (uint)index >= (uint)Count
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : _pages[index / PageSize][index % PageSize];

    internal StationaryCells(ushort[] source)
    {
        Count = source.Length;
        _pages = new ushort[(Count - 1) / PageSize + 1][];
        for (int i = 0; i < _pages.Length; i++)
            _pages[i] = Page(source, i).ToArray();
    }

    private StationaryCells(int count, ushort[][] pages) => (Count, _pages) = (count, pages);

    internal static int PageIndex(int cell) => cell / PageSize;

    internal StationaryCells Update(ushort[] source, HashSet<int> editedPages)
    {
        ushort[][]? next = null;
        foreach (int i in editedPages)
        {
            var current = Page(source, i);
            if (Equal(current, _pages[i])) continue;
            next ??= (ushort[][])_pages.Clone();
            next[i] = current.ToArray();
        }
        return next is null ? this : new(Count, next);
    }

    internal bool Matches(ushort[] source)
    {
        if (source.Length != Count) return false;
        for (int i = 0; i < _pages.Length; i++)
            if (!Equal(Page(source, i), _pages[i])) return false;
        return true;
    }

    private static ReadOnlySpan<ushort> Page(ushort[] source, int page)
    {
        int start = page * PageSize;
        return source.AsSpan(start, Math.Min(PageSize, source.Length - start));
    }

    private static bool Equal(ReadOnlySpan<ushort> left, ReadOnlySpan<ushort> right) =>
        MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));

    public IEnumerator<ushort> GetEnumerator()
    {
        foreach (var page in _pages)
            foreach (var cell in page) yield return cell;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
