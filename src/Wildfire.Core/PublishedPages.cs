using System.Collections;
using System.Runtime.InteropServices;

namespace Wildfire.Core;

/// <summary>An immutable field with independently shared pages. A retained
/// view never aliases the simulator's reusable workspace.</summary>
public sealed class PublishedPages<T> : IReadOnlyList<T> where T : unmanaged
{
    private const int PageSize = 4096;
    private readonly T[][] _pages;
    public int Count { get; }
    public T this[int index] => (uint)index >= (uint)Count
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : _pages[index / PageSize][index % PageSize];

    // Only a proven stationary snapshot can skip heat and flame scans.
    internal bool FromStationarySnapshot { get; }

    internal PublishedPages(T[] source, bool stationary)
    {
        FromStationarySnapshot = stationary;
        Count = source.Length;
        _pages = new T[(Count - 1) / PageSize + 1][];
        for (int i = 0; i < _pages.Length; i++)
            _pages[i] = Page(source, i).ToArray();
    }

    private PublishedPages(int count, T[][] pages, bool stationary) =>
        (Count, _pages, FromStationarySnapshot) = (count, pages, stationary);

    /// <summary>Read the remainder of one contiguous page from a flat cell index.</summary>
    public ReadOnlySpan<T> ReadPage(int start)
    {
        if ((uint)start >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(start));
        return _pages[start / PageSize].AsSpan(start % PageSize);
    }

    internal static int PageIndex(int cell) => cell / PageSize;

    internal PublishedPages<T> Update(T[] source, bool stationary, HashSet<int>? editedPages = null)
    {
        T[][]? next = null;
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
            var current = Page(source, i);
            if (Equal(current, _pages[i])) return;
            next ??= (T[][])_pages.Clone();
            next[i] = current.ToArray();
        }
    }

    internal bool Matches(T[] source)
    {
        if (source.Length != Count) return false;
        for (int i = 0; i < _pages.Length; i++)
            if (!Equal(Page(source, i), _pages[i])) return false;
        return true;
    }

    private static ReadOnlySpan<T> Page(T[] source, int page)
    {
        int start = page * PageSize;
        return source.AsSpan(start, Math.Min(PageSize, source.Length - start));
    }

    private static bool Equal(ReadOnlySpan<T> left, ReadOnlySpan<T> right) =>
        MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));

    public IEnumerator<T> GetEnumerator()
    {
        foreach (var page in _pages)
            foreach (var cell in page) yield return cell;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
