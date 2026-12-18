using System.Reflection;
using System.Runtime.InteropServices;
using Timberborn.TerrainSystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Compare the entire padded map in storage order when its packed projection is unchanged.</summary>
internal sealed class VerifiedTerrainVoxels
{
    private static readonly FieldInfo? Storage = FindStorage();
    private List<uint>? _verified;
    private byte[] _image = Array.Empty<byte>();
    private int _stride, _verticalStride;

    // Only use the backing array if the installed getter is exactly "return field[index]".
    // Different implementations, stripped metadata and replacement services keep the public read.
    private static FieldInfo? FindStorage()
    {
        try
        {
            var getter = typeof(TerrainMap).GetMethod(nameof(TerrainMap.UnsafeIsTerrainVoxel), new[] { typeof(int) });
            var il = getter?.GetMethodBody()?.GetILAsByteArray();
            // ldarg.0, ldfld <token>, ldarg.1, ldelem.u1, ret
            if (il is not { Length: 9 } || il[0] != 0x02 || il[1] != 0x7b || il[6] != 0x03 ||
                il[7] != 0x91 || il[8] != 0x2a) return null;
            var field = typeof(TerrainMap).GetField("_terrainVoxels", BindingFlags.Instance | BindingFlags.NonPublic);
            return field?.FieldType == typeof(bool[]) && field.MetadataToken == BitConverter.ToInt32(il, 2) ? field : null;
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or MemberAccessException)
        {
            return null;
        }
    }

    internal bool MatchesOrStage(TerrainMap map, List<uint> solid, int stride, int verticalStride)
    {
        if (Storage?.GetValue(map) is not bool[] values) return false;
        var bytes = MemoryMarshal.AsBytes(values.AsSpan());
        if (ReferenceEquals(_verified, solid) && stride == _stride && verticalStride == _verticalStride &&
            TerrainBytes.Same(bytes, _image)) return true;

        // Do not publish a new image until every packed word has been checked.
        _verified = null;
        if (_image.Length != bytes.Length) _image = new byte[bytes.Length];
        bytes.CopyTo(_image);
        _stride = stride;
        _verticalStride = verticalStride;
        return false;
    }

    internal void Confirm(List<uint> solid) => _verified = solid;
}
