using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Wildfire.Timberborn.Mapping;

// A harvest usually changes only a few of thousands of immutable owner and
// cell records. Share untouched pages, without chaining past registries.
internal sealed class MaterialPages<TKey, TValue> : IReadOnlyDictionary<TKey, TValue> where TKey : struct
{
    private const int Bits = 7;
    private const int Size = 1 << Bits;
    private readonly Dictionary<TKey, TValue>?[] _pages;
    private bool[]? _written = new bool[Size];

    internal static readonly MaterialPages<TKey, TValue> Empty = new MaterialPages<TKey, TValue>().Publish();
    internal MaterialPages() => _pages = new Dictionary<TKey, TValue>?[Size];

    internal MaterialPages(MaterialPages<TKey, TValue> previous)
    {
        if (previous._written is not null) throw new InvalidOperationException("Cannot fork an unfinished material plan.");
        _pages = (Dictionary<TKey, TValue>?[])previous._pages.Clone();
        Count = previous.Count;
    }

    internal MaterialPages<TKey, TValue> Publish()
    {
        _written = null;
        return this;
    }

    // Mix high and low bits so vertically stacked cells spread across pages.
    private static int Index(TKey key) => (int)(unchecked((uint)key.GetHashCode() * 2654435769u) >> (32 - Bits));

    private Dictionary<TKey, TValue> Edit(TKey key)
    {
        if (_written is null) throw new InvalidOperationException("Cannot edit published material.");
        int index = Index(key);
        var page = _pages[index];
        if (_written[index]) return page!;
        var copy = page is null ? new Dictionary<TKey, TValue>() : new Dictionary<TKey, TValue>(page);
        _written[index] = true;
        return _pages[index] = copy;
    }

    public int Count { get; private set; }
    public bool ContainsKey(TKey key) => _pages[Index(key)]?.ContainsKey(key) == true;

    public bool TryGetValue(TKey key, out TValue value)
    {
        if (_pages[Index(key)] is { } page) return page.TryGetValue(key, out value);
        value = default!;
        return false;
    }

    public TValue this[TKey key]
    {
        get => (_pages[Index(key)] ?? throw new KeyNotFoundException())[key];
        internal set
        {
            var page = Edit(key);
            int before = page.Count;
            page[key] = value;
            Count += page.Count - before;
        }
    }

    internal bool TryAdd(TKey key, TValue value)
    {
        if (!Edit(key).TryAdd(key, value)) return false;
        Count++;
        return true;
    }

    internal void Add(TKey key, TValue value)
    {
        Edit(key).Add(key, value);
        Count++;
    }

    internal bool Remove(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (!Edit(key).Remove(key, out value)) return false;
        Count--;
        return true;
    }

    public IEnumerable<TKey> Keys => this.Select(pair => pair.Key);
    public IEnumerable<TValue> Values
    {
        get
        {
            foreach (var page in _pages)
                if (page is not null)
                    foreach (var value in page.Values)
                        yield return value;
        }
    }

    // A page is shared only if no key on it was written. Visit both
    // directions separately to include removals as well as arrivals.
    internal IEnumerable<KeyValuePair<TKey, TValue>> Unshared(MaterialPages<TKey, TValue>? other)
    {
        for (int i = 0; i < Size; i++)
            if (_pages[i] is { } page && !ReferenceEquals(other?._pages[i], page))
                foreach (var pair in page)
                    yield return pair;
    }

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => Unshared(null).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
