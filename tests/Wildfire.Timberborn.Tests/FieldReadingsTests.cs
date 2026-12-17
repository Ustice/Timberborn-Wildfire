using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class FieldReadingsTests
{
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
