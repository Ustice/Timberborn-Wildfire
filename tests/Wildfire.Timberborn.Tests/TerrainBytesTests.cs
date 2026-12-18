using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class TerrainBytesTests
{
    [Fact]
    public void EveryByteIncludingThePartialTailCanInvalidateTheMap()
    {
        var source = new byte[129];
        new Random(31).NextBytes(source);
        for (int length = 0; length < source.Length; length++)
        {
            var current = source.AsSpan(1, length);
            var saved = current.ToArray();
            Assert.True(TerrainBytes.Same(current, saved));
            Assert.False(TerrainBytes.Same(source.AsSpan(0, length), source.AsSpan(0, length + 1)));
            for (int index = 0; index < length; index++)
            {
                saved[index] ^= 1;
                Assert.False(TerrainBytes.Same(current, saved));
                saved[index] ^= 1;
            }
        }
    }
}
