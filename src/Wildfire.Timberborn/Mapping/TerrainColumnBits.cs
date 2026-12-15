using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Lossless column-major terrain. Expand only for readers that require ordered fire indices.</summary>
internal static class TerrainColumnBits
{
    internal const int Width = 32;

    internal static bool IsSurface(FireGrid terrain, List<uint> words, int x, int y, int ceiling)
    {
        if (ceiling <= 0 || ceiling > terrain.Depth) return false;
        int offset = (x + y * terrain.Width) * (1 + (terrain.Depth - 1) / Width);
        bool Solid(int z) => (words[offset + z / Width] & (1u << (z % Width))) != 0;
        return Solid(ceiling - 1) && (ceiling == terrain.Depth || !Solid(ceiling));
    }

    internal static IEnumerable<int> Expand(FireGrid terrain, IReadOnlyList<uint> words)
    {
        int stride = terrain.Width * terrain.Height;
        int perColumn = 1 + (terrain.Depth - 1) / Width;
        if (words.Count != stride * perColumn) throw new ArgumentException("Incomplete native terrain.");
        for (int z = 0; z < terrain.Depth; z++)
        {
            uint mask = 1u << (z % Width);
            for (int xy = 0; xy < stride; xy++)
                if ((words[xy * perColumn + z / Width] & mask) != 0)
                    yield return xy + stride * z;
        }
    }
}
