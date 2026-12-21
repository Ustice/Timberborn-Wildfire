namespace Wildfire.Core;

// Rotate competing offers within each connected set of cells. Keep the
// original settlement-wide rotation for unrelated devices sharing the
// upload budget. The host supplies offers in stable entity order.
internal sealed class AirOfferRotation<T> where T : class
{
    private sealed class Group
    {
        public Group? Parent;
        public readonly List<T> Members = new();
        public int Next;

        public Group Root()
        {
            var group = this;
            while (group.Parent is { } parent) group = parent;
            if (group != this) Parent = group;
            return group;
        }
    }

    private readonly List<Group> _groups = new();
    private readonly Dictionary<int, Group> _cells = new();

    internal void Share(int offer, int cell)
    {
        var group = _groups[offer].Root();
        if (_cells.TryAdd(cell, group)) return;
        // A long air stream can link two previously separate crossings.
        var other = _cells[cell].Root();
        if (other != group) group.Parent = other;
    }

    internal void Rotate(List<T> offers, uint tick, Action<AirOfferRotation<T>, int, T> mark)
    {
        if (offers.Count < 2 || tick == 0) return;
        if (offers.Count == 2)
        {
            if ((tick & 1) != 0) (offers[0], offers[1]) = (offers[1], offers[0]);
            return;
        }

        int count = offers.Count;
        while (_groups.Count < count) _groups.Add(new Group());
        for (int i = 0; i < count; ++i) mark(this, i, offers[i]);
        for (int i = 0; i < count; ++i) _groups[i].Root().Members.Add(offers[i]);

        // Keep each group's slots in the global rotation. For every slot
        // draw its next member starting at tick modulo that group's size.
        int first = (int)(tick % (uint)count);
        for (int i = 0; i < count; ++i)
        {
            var group = _groups[(first + i) % count].Root();
            int start = (int)(tick % (uint)group.Members.Count);
            offers[i] = group.Members[(start + group.Next++) % group.Members.Count];
        }

        // Reuse storage across fire steps without retaining callbacks or
        // carrying a connection into the next power or staffing change.
        _cells.Clear();
        for (int i = 0; i < count; ++i)
        {
            _groups[i].Parent = null;
            _groups[i].Next = 0;
            _groups[i].Members.Clear();
        }
    }
}
