using System.Collections;

namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornNativeMaterialRegistry
{
    // Each published page is immutable. Its identity covers both visible
    // slots and hidden contributors, even across sibling plans.
    internal IEnumerable<IReadOnlyDictionary<int, TimberbornResolvedMaterialCell>> DesiredPages => _cells.Pages;

    // Stage writes only to a new map. Published maps never change, so a
    // single delivery can share untouched pages without retaining old maps.
    private sealed class RegistryMap<TKey, TValue> : IReadOnlyDictionary<TKey, TValue> where TKey : struct
    {
        private const int PageCount = 64;
        private static readonly Dictionary<TKey, TValue> EmptyPage = new();
        private readonly Dictionary<TKey, TValue>[] _pages;
        private readonly int _capacity;
        private ulong _writable;

        internal RegistryMap(int capacity = 0)
        {
            _pages = new Dictionary<TKey, TValue>[PageCount];
            Array.Fill(_pages, EmptyPage);
            _capacity = capacity / PageCount;
        }

        internal RegistryMap(RegistryMap<TKey, TValue> source)
        {
            _pages = (Dictionary<TKey, TValue>[])source._pages.Clone();
            Count = source.Count;
        }

        // Include high bits so a column on a power-of-two map can span pages.
        private static int Page(TKey key)
        {
            int hash = key.GetHashCode();
            return (hash ^ (hash >> 8) ^ (hash >> 16)) & (PageCount - 1);
        }

        private Dictionary<TKey, TValue> Writable(TKey key)
        {
            int i = Page(key);
            ulong bit = 1UL << i;
            if ((_writable & bit) == 0)
            {
                var prior = _pages[i];
                _pages[i] = prior.Count == 0 ? new(_capacity) : new(prior);
                _writable |= bit;
            }
            return _pages[i];
        }

        internal IEnumerable<IReadOnlyDictionary<TKey, TValue>> Pages => _pages;
        public int Count { get; private set; }
        public IEnumerable<TKey> Keys => this.Select(pair => pair.Key);

        // Yield from the pages so Mono needs only one iterator for a full walk.
        public IEnumerable<TValue> Values
        {
            get
            {
                foreach (var page in _pages)
                    foreach (var pair in page) yield return pair.Value;
            }
        }

        public bool ContainsKey(TKey key) => _pages[Page(key)].ContainsKey(key);
        public bool TryGetValue(TKey key, out TValue value) => _pages[Page(key)].TryGetValue(key, out value);
        public TValue this[TKey key]
        {
            get => _pages[Page(key)][key];
            set
            {
                var page = Writable(key);
                int before = page.Count;
                page[key] = value;
                Count += page.Count - before;
            }
        }

        internal bool TryAdd(TKey key, TValue value)
        {
            if (!Writable(key).TryAdd(key, value)) return false;
            Count++;
            return true;
        }

        internal void Add(TKey key, TValue value)
        {
            Writable(key).Add(key, value);
            Count++;
        }

        internal bool Remove(TKey key, out TValue value)
        {
            if (!Writable(key).Remove(key, out value)) return false;
            Count--;
            return true;
        }

        public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator()
        {
            foreach (var page in _pages)
                foreach (var pair in page) yield return pair;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
