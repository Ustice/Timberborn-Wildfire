using System.Runtime.InteropServices;

namespace Wildfire.Timberborn.Runtime;

internal static class TerrainBytes
{
    // Unity's Mono runtime spends about a millisecond comparing the soil
    // columns and voxel image on Plains. Compare 32 bytes per iteration.
    // Both inputs have the same length, including any incomplete last word.
    internal static bool Same(ReadOnlySpan<byte> current, ReadOnlySpan<byte> saved)
    {
        if (current.Length != saved.Length) return false;
        var a = MemoryMarshal.Cast<byte, ulong>(current);
        var b = MemoryMarshal.Cast<byte, ulong>(saved);
        int i = 0;
        for (; i <= a.Length - 4; i += 4)
            if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2] || a[i + 3] != b[i + 3])
                return false;

        int tail = i * sizeof(ulong);
        return current[tail..].SequenceEqual(saved[tail..]);
    }
}
