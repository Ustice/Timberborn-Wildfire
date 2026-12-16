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
        var sample = NaturalIgnitionSample.At(opportunity, WorkshopCount, _vegetation.Count);
        foreach (var source in _workshops.Window(sample.Workshops)) yield return source;
        foreach (var source in _vegetation.Window(sample.Vegetation)) yield return source;
    }

    internal IEnumerable<NaturalIgnitionSource> Review(NaturalIgnitionKind kind, Guid after) =>
        Group(kind).Review(after);

    private sealed class Sources
    {
        private readonly SortedDictionary<Guid, NaturalIgnitionSource> _sources = new();
        private NaturalIgnitionSource[]? _ordered;
        internal int Count => _sources.Count;
        internal void Add(NaturalIgnitionSource source) { _sources.Add(source.Id, source); _ordered = null; }
        internal void Remove(NaturalIgnitionSource source) { if (_sources.Remove(source.Id)) _ordered = null; }
        internal void Clear() { _sources.Clear(); _ordered = null; }

        private NaturalIgnitionSource[] Ordered => _ordered ??= _sources.Values.ToArray();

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
            for (int i = 0; i < snapshot.Length; i++)
            {
                var source = snapshot[(low + i) % snapshot.Length];
                if (ReferenceEquals(snapshot, _ordered) ||
                    (_sources.TryGetValue(source.Id, out var current) && ReferenceEquals(source, current)))
                    yield return source;
            }
        }

        internal IEnumerable<NaturalIgnitionSource> Window(IgnitionWindow window)
        {
            var ordered = Ordered;
            for (int i = 0; i < window.Count; i++)
                yield return ordered[(window.Start + i) % ordered.Length];
        }
    }
}
