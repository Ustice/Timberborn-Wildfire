using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class FieldReadingsTests
{
    [Fact]
    public void SiblingCapturesCanExtendTheSameLayoutWithoutLeakingReadings()
    {
        var parent = new FieldReadings<int>(new FieldReadings<int>(1024));
        for (int i = 8; i < 16; i++) parent[i] = 1;
        var left = new FieldReadings<int>(parent);
        var right = new FieldReadings<int>(parent);
        left[0] = 2;
        right[1023] = 3;
        parent[99] = 4;
        Assert.Equal(8, parent.NextStored(0));
        Assert.Equal(8, right.NextStored(0));
        Assert.Equal(0, left.NextStored(0));
        Assert.Equal(1, parent[9]);
        Assert.Equal(0, left[9]);
        Assert.Equal(0, right[9]);
        Assert.Equal(2, left[0]);
        Assert.Equal(0, parent[0]);
        Assert.Equal(0, right[0]);
        Assert.Equal(3, right[1023]);
        Assert.Equal(0, left[1023]);
        Assert.Equal(0, parent[1023]);
        Assert.Equal(4, parent[99]);
        Assert.Equal(0, left[99]);
        Assert.Equal(0, right[99]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(17)]
    [InlineData(65537)]
    public void AlternatingDryAndFloodedCapturesRetainIndependentUnorderedReadings(int count)
    {
        var original = new FieldReadings<int>(count);
        for (int i = 0; i < count; i++) original[i] = -i;
        var dry = new FieldReadings<int>(original);
        var partial = new FieldReadings<int>(dry);
        var order = Enumerable.Range(0, count).ToArray();
        new Random(42).Shuffle(order);
        foreach (int i in order)
            if (i % 41 == 0) partial[i] = i + 1;
        var flooded = new FieldReadings<int>(partial);
        foreach (int i in order) flooded[i] = i + 2;
        var drained = new FieldReadings<int>(flooded);
        Assert.Equal(count, drained.Length);
        // The first dry snapshot after a flood is still dense. Only the
        // next one can skip every block using the observed occupancy.
        Assert.Equal(0, drained.NextStored(0));
        Assert.Equal(count, new FieldReadings<int>(drained).NextStored(0));
        var stored = new List<int>();
        for (int i = partial.NextStored(0); i < count; i = partial.NextStored(i + 1))
            if (partial[i] != 0) stored.Add(i);
        Assert.Equal(Enumerable.Range(0, count).Where(i => i % 41 == 0), stored);
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(-i, original[i]);
            Assert.Equal(0, dry[i]);
            Assert.Equal(i % 41 == 0 ? i + 1 : 0, partial[i]);
            Assert.Equal(i + 2, flooded[i]);
            Assert.Equal(0, drained[i]);
        }
    }
}
