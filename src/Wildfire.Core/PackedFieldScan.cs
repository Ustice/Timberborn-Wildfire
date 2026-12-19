namespace Wildfire.Core;

internal static class PackedFieldScan
{
    // Each mask repeats the same bits for every cell in a word. Combining
    // words can rule out a whole run, never establish a particular match.
    internal static int Find(ReadOnlySpan<ulong> words, int start, ulong mask)
    {
        int i = start;
        for (; i <= words.Length - 8; i += 8)
        {
            ulong bits = words[i] | words[i + 1] | words[i + 2] | words[i + 3] |
                words[i + 4] | words[i + 5] | words[i + 6] | words[i + 7];
            if ((bits & mask) != 0) break;
        }
        while (i < words.Length && (words[i] & mask) == 0) i++;
        return i;
    }
}
