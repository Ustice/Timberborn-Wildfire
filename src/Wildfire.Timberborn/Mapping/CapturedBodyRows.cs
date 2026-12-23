using Body = Wildfire.Timberborn.Mapping.TimberbornInitialMaterialBody;
using RefreshEntry = Wildfire.Timberborn.Mapping.TimberbornInitialWorldCapture.BodyRefresh;

namespace Wildfire.Timberborn.Mapping;

// Canonical owner order. A delivery or growth change replaces only the pages
// containing the affected owners. Shared pages contain no native handles.
internal sealed class CapturedBodyRows : IReadOnlyList<Body>
{
    private const int PageSize = 128;
    private readonly Body[][] _pages;
    private readonly object _version = new();
    private readonly object? _previous;
    private readonly int[]? _slots;

    private CapturedBodyRows(Body[][] pages, int count, object? previous = null, int[]? slots = null)
    {
        _pages = pages;
        Count = count;
        _previous = previous;
        _slots = slots;
    }

    public int Count { get; }
    public Body this[int index] => (uint)index < (uint)Count
        ? _pages[index / PageSize][index % PageSize]
        : throw new ArgumentOutOfRangeException(nameof(index));

    public IEnumerator<Body> GetEnumerator()
    {
        foreach (var page in _pages)
            foreach (var body in page) yield return body;
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    internal static CapturedBodyRows Project<T>(T[] ordered, Converter<T, Body> select)
    {
        var pages = new Body[(ordered.Length + PageSize - 1) / PageSize][];
        int offset = 0;
        for (int n = 0; n < pages.Length; n++)
        {
            var page = new Body[Math.Min(PageSize, ordered.Length - offset)];
            for (int i = 0; i < page.Length; i++) page[i] = select(ordered[offset++]);
            pages[n] = page;
        }
        return new(pages, ordered.Length);
    }

    // Keep the preceding token alone. A long sequence of edits must not pin
    // a chain of obsolete readings or authorize comparison with a sibling.
    internal bool TryGetRefresh(CapturedBodyRows previous, out ReadOnlySpan<int> slots)
    {
        slots = ReferenceEquals(_previous, previous._version) ? _slots : default;
        return !slots.IsEmpty;
    }

    internal CapturedBodyRows? Refresh(IReadOnlyList<RefreshEntry> changes, TimberbornInventoryDeclarationCapture inventories)
    {
        var pages = (Body[][])_pages.Clone();
        var slots = new int[changes.Count];
        int previous = -1;
        for (int n = 0; n < slots.Length; n++)
        {
            var change = changes[n];
            int i = change.Index;
            if (i <= previous || i >= Count) return null;
            var roles = inventories.Bodies[i];
            if (roles.EntityId != change.Roles.EntityId || !roles.Declarations.SequenceEqual(change.Roles.Declarations) ||
                this[i].CompareLayout(change.Body, exactStock: false) is not (MaterialLayoutChange.None or MaterialLayoutChange.MaterialContents))
                return null;
            int page = i / PageSize;
            if (ReferenceEquals(pages[page], _pages[page])) pages[page] = (Body[])_pages[page].Clone();
            pages[page][i % PageSize] = change.Body;
            slots[n] = i;
            previous = i;
        }
        return new(pages, Count, _version, slots);
    }
}
