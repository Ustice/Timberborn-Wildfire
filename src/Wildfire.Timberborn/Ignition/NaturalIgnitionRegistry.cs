using Timberborn.SingletonSystem;

namespace Wildfire.Timberborn.Ignition;

public sealed class NaturalIgnitionRegistry : IUnloadableSingleton
{
    public const int ObservationLimit = 64;
    private readonly SortedDictionary<Guid, NaturalIgnitionSource> _sources = new();
    private NaturalIgnitionSource[]? _ordered;
    internal int Count => _sources.Count;
    internal void Add(NaturalIgnitionSource source) { _sources.Add(source.Id, source); _ordered = null; }
    internal void Remove(NaturalIgnitionSource source) { if (_sources.Remove(source.Id)) _ordered = null; }
    public void Unload() { _sources.Clear(); _ordered = null; }

    internal IEnumerable<NaturalIgnitionSource> Observe(uint opportunity)
    {
        _ordered ??= _sources.Values.ToArray();
        if (_ordered.Length == 0) yield break;
        int start = (int)((ulong)opportunity * ObservationLimit % (uint)_ordered.Length);
        for (int i = 0; i < Math.Min(ObservationLimit, _ordered.Length); i++)
            yield return _ordered[(start + i) % _ordered.Length];
    }
}
