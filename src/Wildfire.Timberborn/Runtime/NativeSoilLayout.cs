using System.Runtime.InteropServices;
using Timberborn.MapIndexSystem;
using Timberborn.TerrainSystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>The verified cell and native index of each sampled soil surface, in native iteration order.</summary>
internal sealed class NativeSoilLayout
{
    private List<uint>? _solid;
    private int _stride, _verticalStride, _max;
    private byte[] _counts = Array.Empty<byte>();
    private byte[] _columns = Array.Empty<byte>();
    internal readonly List<(int Cell, int Index)> Surfaces = new();

    // Terrain voxels and settled soil columns can change on different ticks.
    // A matching solid alone cannot establish that a ledge still has soil.
    internal bool MatchOrBegin(List<uint> solid, MapIndexService indices, IThreadSafeColumnTerrainMap map)
    {
        var counts = map.ColumnCounts.AsSpan;
        var columns = MemoryMarshal.AsBytes(map.TerrainColumns.AsSpan);
        if (ReferenceEquals(_solid, solid) && _stride == indices.Stride && _verticalStride == indices.VerticalStride &&
            _max == map.MaxColumnCount && TerrainBytes.Same(counts, _counts) && TerrainBytes.Same(columns, _columns))
            return true;

        _solid = null;
        Surfaces.Clear();
        _stride = indices.Stride;
        _verticalStride = indices.VerticalStride;
        _max = map.MaxColumnCount;
        if (_counts.Length != counts.Length) _counts = new byte[counts.Length];
        if (_columns.Length != columns.Length) _columns = new byte[columns.Length];
        counts.CopyTo(_counts);
        columns.CopyTo(_columns);
        return false;
    }

    internal void Complete(List<uint> solid) => _solid = solid;
}
