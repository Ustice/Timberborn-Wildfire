using Wildfire.Timberborn.Simulation;
using Xunit;

namespace Wildfire.Timberborn.Tests;

public sealed class PackedCellReadbackTests
{
    [Fact]
    public void ReadsExactRangeMasksUpperBitsAndRetainsIndependentSnapshots()
    {
        uint[] source = [0xdeadffff, 0xabcd1234, 0xffff0000];
        void Read(uint[] destination, int count)
        {
            Assert.Equal(source.Length, count);
            Array.Copy(source, destination, count);
        }
        var first = TimberbornPackedCellReadback.Read(3, Read);
        source[0] = 0x01234567;
        var second = TimberbornPackedCellReadback.Read(3, Read);
        Assert.Equal(new ushort[] { 65535, 0x1234, 0 }, first);
        Assert.Equal(new ushort[] { 0x4567, 0x1234, 0 }, second);
        Assert.Throws<InvalidOperationException>(() => TimberbornPackedCellReadback.Read(3,
            (_, _) => throw new InvalidOperationException("GPU read failed")));
        Assert.Equal(second, TimberbornPackedCellReadback.Read(3, Read));
        Assert.Equal(65535, first[0]);
    }
}
