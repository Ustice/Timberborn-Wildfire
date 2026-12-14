using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// Entity targets are stable for the session. Never key a stump by map column:
// another tree can grow on the same tile and buildings can be stacked above.
internal sealed class StumpFlameAnchors : IDisposable
{
    private readonly SortedDictionary<uint, uint> _levels = new();
    private ComputeBuffer? _buffer;
    private bool _dirty = true;

    internal void Record(uint target, int level)
    {
        if (target == 0 || level < 0) return;
        if (_levels.TryAdd(target, (uint)level)) _dirty = true;
    }

    internal void Bind(Material flame, ComputeBuffer targets)
    {
        if (!_dirty || !flame.HasProperty("_StumpCount")) return;
        int count = _levels.Count;
        if (_buffer is null || _buffer.count < count)
        {
            _buffer?.Dispose();
            _buffer = new ComputeBuffer(Math.Max(16, Mathf.NextPowerOfTwo(count)), 2 * sizeof(uint));
            _buffer.name = "wildfire.stump_anchors";
        }
        var entries = new Anchor[Math.Max(1, count)];
        int i = 0;
        foreach (var pair in _levels) entries[i++] = new(pair.Key, pair.Value);
        _buffer.SetData(entries);
        flame.SetBuffer("_StumpRoots", _buffer);
        flame.SetBuffer("_MaterialTargetIds", targets);
        flame.SetInt("_StumpCount", count);
#if WILDFIRE_VERIFY_PROJECTION
        Debug.Log($"wildfire_short_tree_anchors count={count}");
#endif
        _dirty = false;
    }

    public void Dispose() => _buffer?.Dispose();
    private readonly record struct Anchor(uint Target, uint Level);
}
