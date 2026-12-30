using Timberborn.SingletonSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ignition;

public sealed class NaturalIgnitionRegistry : IUnloadableSingleton
{
    public const int ObservationLimit = NaturalIgnitionSample.Limit;
    private readonly Sources _workshops = new();
    private readonly Sources _vegetation = new();

    internal int WorkshopCount => _workshops.Count;
    internal int Count => WorkshopCount + _vegetation.Count;
    private Sources Group(NaturalIgnitionKind kind) =>
        kind == NaturalIgnitionKind.FireUsingBuilding ? _workshops : _vegetation;

    internal void Add(NaturalIgnitionSource source) => Group(source.Kind).Add(source);
    internal void Remove(NaturalIgnitionSource source) => Group(source.Kind).Remove(source);
    public void Unload() { _workshops.Clear(); _vegetation.Clear(); }

    internal IEnumerable<NaturalIgnitionSource> Observe(uint opportunity)
    {
        // Both windows must use the owners we counted, even if a plant
        // disappears while we inspect the workshops.
        var workshops = _workshops.Ordered;
        var vegetation = _vegetation.Ordered;
        var sample = NaturalIgnitionSample.At(opportunity, workshops.Length, vegetation.Length);
        foreach (var source in _workshops.Window(workshops, sample.Workshops)) yield return source;
        foreach (var source in _vegetation.Window(vegetation, sample.Vegetation)) yield return source;
    }

    internal IEnumerable<NaturalIgnitionSource> Review(NaturalIgnitionKind kind, Guid after) =>
        Group(kind).Review(after);

    private sealed class Sources
    {
        private readonly SortedDictionary<Guid, NaturalIgnitionSource> _sources = new();
        private NaturalIgnitionSource[]? _ordered;

        internal int Count => _sources.Count;
        internal NaturalIgnitionSource[] Ordered => _ordered ??= _sources.Values.ToArray();

        internal void Add(NaturalIgnitionSource source) { _sources.Add(source.Id, source); _ordered = null; }

        internal void Remove(NaturalIgnitionSource source)
        {
            if (!IsCurrent(source)) return;
            _sources.Remove(source.Id);
            _ordered = null;
        }

        private bool IsCurrent(NaturalIgnitionSource source) =>
            _sources.TryGetValue(source.Id, out var current) && ReferenceEquals(source, current);

        internal void Clear() { _sources.Clear(); _ordered = null; }

        // A harvest may change the registry while the player is searching.
        // Finish the original sweep, skipping removed or replaced owners.
        internal IEnumerable<NaturalIgnitionSource> Review(Guid after)
        {
            var snapshot = Ordered;
            int low = 0, high = snapshot.Length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (snapshot[mid].Id.CompareTo(after) <= 0) low = mid + 1;
                else high = mid;
            }
            foreach (var source in Window(snapshot, new(low, snapshot.Length))) yield return source;
        }

        internal IEnumerable<NaturalIgnitionSource> Window(NaturalIgnitionSource[] snapshot, IgnitionWindow window)
        {
            for (int i = 0; i < window.Count; i++)
            {
                var source = snapshot[(window.Start + i) % snapshot.Length];
                if (ReferenceEquals(snapshot, _ordered) || IsCurrent(source)) yield return source;
            }
        }
    }
}
