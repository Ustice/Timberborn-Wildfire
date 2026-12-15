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
    private Sources Group(NaturalIgnitionSource source) =>
        source.Kind == NaturalIgnitionKind.FireUsingBuilding ? _workshops : _vegetation;

    internal void Add(NaturalIgnitionSource source) => Group(source).Add(source);
    internal void Remove(NaturalIgnitionSource source) => Group(source).Remove(source);
    public void Unload() { _workshops.Clear(); _vegetation.Clear(); }

    internal IEnumerable<NaturalIgnitionSource> Observe(uint opportunity)
    {
        var sample = NaturalIgnitionSample.At(opportunity, WorkshopCount, _vegetation.Count);
        foreach (var source in _workshops.Window(sample.Workshops)) yield return source;
        foreach (var source in _vegetation.Window(sample.Vegetation)) yield return source;
    }

    private sealed class Sources
    {
        private readonly SortedDictionary<Guid, NaturalIgnitionSource> _sources = new();
        private NaturalIgnitionSource[]? _ordered;
        internal int Count => _sources.Count;
        internal void Add(NaturalIgnitionSource source) { _sources.Add(source.Id, source); _ordered = null; }
        internal void Remove(NaturalIgnitionSource source) { if (_sources.Remove(source.Id)) _ordered = null; }
        internal void Clear() { _sources.Clear(); _ordered = null; }

        internal IEnumerable<NaturalIgnitionSource> Window(IgnitionWindow window)
        {
            var ordered = _ordered ??= _sources.Values.ToArray();
            for (int i = 0; i < window.Count; i++)
                yield return ordered[(window.Start + i) % ordered.Length];
        }
    }
}
