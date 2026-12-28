using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Wildfire.Core;

internal static class PackedFieldScan
{
    internal const ulong FourCells = 0x0001000100010001UL;
    internal const ulong TwoTransportCells = 0x0000000100000001UL;

    // The mask repeats the same bits for every cell. Combining adjacent
    // words can rule out a whole block, never establish a particular match.
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Block
    {
        private readonly ulong _a, _b, _c, _d, _e, _f, _g, _h;
        internal ulong Bits => _a | _b | _c | _d | _e | _f | _g | _h;
    }

    // OR the packed words once when an immutable page is copied. A
    // repeated mask can then rule out the whole page on later queries.
    internal static ulong Summarize(ReadOnlySpan<byte> bytes)
    {
        // Always scan a short last page if the cast would truncate it.
        if (bytes.Length % 64 != 0) return ulong.MaxValue;
        ulong bits = 0;
        foreach (ref readonly var block in MemoryMarshal.Cast<byte, Block>(bytes)) bits |= block.Bits;
        return bits;
    }

    // Return the matching word index, or words.Length when none remain.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int Find(ReadOnlySpan<ulong> words, int start, ulong mask)
    {
        // A plume often covers adjacent cells. Keep short gaps on the
        // direct path instead of making another view for every match.
        int group = start;
        while (group < words.Length && group - start < 4)
        {
            if ((words[group] & mask) != 0) return group;
            group++;
        }
        return group == words.Length ? group : FindDistant(words, group, mask);
    }

    private static int FindDistant(ReadOnlySpan<ulong> words, int group, ulong mask)
    {
        var blocks = MemoryMarshal.Cast<ulong, Block>(words[group..]);
        int i = 0;
        while (i < blocks.Length && (blocks[i].Bits & mask) == 0) i++;
        group += 8 * i;
        // Check the first candidate block or the remaining partial block.
        while (group < words.Length && (words[group] & mask) == 0) group++;
        return group;
    }
}
