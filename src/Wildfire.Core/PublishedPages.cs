using System.Collections;
using System.Runtime.InteropServices;

namespace Wildfire.Core;

/// <summary>An immutable field with independently shared pages. A retained
/// view never aliases the simulator's reusable workspace.</summary>
public sealed class PublishedPages<T> : IReadOnlyList<T> where T : unmanaged
{
    // Heat and air use the same cell ranges so one patch covers both views.
    private const int PageSize = 4096;
    private readonly Page[] _pages;

    private readonly struct Page
    {
        internal readonly T[] Values;
        internal readonly ulong Bits;

        internal Page(ReadOnlySpan<T> source)
        {
            Values = source.ToArray();
            Bits = PackedFieldScan.Summarize(MemoryMarshal.AsBytes(Values.AsSpan()));
        }
    }

    public int Count { get; }
    public T this[int index] => (uint)index >= (uint)Count
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : _pages[index / PageSize].Values[index % PageSize];

    // Only a proven stationary snapshot can skip heat and flame scans.
    internal bool FromStationarySnapshot { get; }

    internal PublishedPages(T[] source, bool stationary)
    {
        FromStationarySnapshot = stationary;
        Count = source.Length;
        _pages = new Page[(Count - 1) / PageSize + 1];
        for (int i = 0; i < _pages.Length; i++)
            _pages[i] = new(Slice(source, i));
    }

    private PublishedPages(int count, Page[] pages, bool stationary) =>
        (Count, _pages, FromStationarySnapshot) = (count, pages, stationary);

    /// <summary>Read the remainder of one contiguous page from a flat cell index.</summary>
    public ReadOnlySpan<T> ReadPage(int start)
    {
        if ((uint)start >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(start));
        return _pages[start / PageSize].Values.AsSpan(start % PageSize);
    }

    // Advance only past pages that cannot contain a match. The caller
    // still checks individual cells, including within a partial cutaway.
    internal ReadOnlySpan<T> NextPage(ref int start, int end, ulong mask)
    {
        while (start < end)
        {
            ref readonly var page = ref _pages[start / PageSize];
            int offset = start % PageSize;
            int length = Math.Min(end - start, page.Values.Length - offset);
            if ((page.Bits & mask) != 0) return page.Values.AsSpan(offset, length);
            start += length;
        }
        return default;
    }

    internal static int PageIndex(int cell) => cell / PageSize;

    internal PublishedPages<T> Update(T[] source, bool stationary, HashSet<int>? editedPages = null)
    {
        Page[]? next = null;
        if (editedPages is null)
        {
            for (int i = 0; i < _pages.Length; i++) Compare(i);
        }
        else
        {
            foreach (int i in editedPages) Compare(i);
        }
        return next is null ? this : new(Count, next, stationary);

        void Compare(int i)
        {
            var current = Slice(source, i);
            if (Equal(current, _pages[i].Values)) return;
            next ??= (Page[])_pages.Clone();
            next[i] = new(current);
        }
    }

    private static ReadOnlySpan<T> Slice(T[] source, int page)
    {
        int start = page * PageSize;
        return source.AsSpan(start, Math.Min(PageSize, source.Length - start));
    }

    private static bool Equal(ReadOnlySpan<T> left, ReadOnlySpan<T> right) =>
        MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));

    public IEnumerator<T> GetEnumerator()
    {
        foreach (var page in _pages)
            foreach (var cell in page.Values) yield return cell;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
