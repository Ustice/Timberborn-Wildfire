using System.Buffers;

namespace Wildfire.Timberborn.Simulation;

internal static class TimberbornPackedCellReadback
{
    // Unity stores one uint per cell. Only the conversion scratch is borrowed;
    // consumers retain an independent ushort snapshot after the GPU read returns.
    internal static ushort[] Read(int count, Action<uint[], int> read)
    {
        var packed = ArrayPool<uint>.Shared.Rent(count);
        try
        {
            read(packed, count);
            var cells = new ushort[count];
            for (int i = 0; i < count; i++) cells[i] = (ushort)(packed[i] & 0xffffu);
            return cells;
        }
        finally { ArrayPool<uint>.Shared.Return(packed); }
    }
}
