using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

internal static class TimberbornCloudNoise
{
    private const int Size = 256;

    public static Texture2D CreateTexture()
    {
        var values = new byte[Size * Size];
        for (uint y = 0; y < Size; y++)
            for (uint x = 0; x < Size; x++)
                values[y * Size + x] = Sample((x + 4096) * 1973 + (y + 4096) * 9277);
        var texture = new Texture2D(Size, Size, TextureFormat.R8, false, true)
        {
            name = "wildfire.cloud_noise",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
        };
        texture.SetPixelData(values, 0);
        texture.Apply(false, true);
        return texture;
    }

    private static byte Sample(uint value)
    {
        unchecked
        {
            value = (value ^ 61u) ^ (value >> 16);
            value *= 9u;
            value ^= value >> 4;
            value *= 0x27d4eb2du;
            value ^= value >> 15;
            return (byte)((value & 0x7fffffffu) >> 23);
        }
    }
}
