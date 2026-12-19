using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFieldValuesTests
{
    [Fact]
    public void ReorderingClearsOldReadingsIncludingContamination()
    {
        var values = new NativeFieldValues<float>(9);
        values.Replace(1, 1, 0.25f, true);
        values.Replace(1, 0, 0, false);
        Assert.Equal(0f, values.Level(1));
        Assert.Equal(0f, values.Extra(1));
    }

    [Fact]
    public void IndependentRefreshesKeepSignedZerosTraceAmountsAndDryContamination()
    {
        var first = new NativeFieldValues<float>(257);
        var next = new NativeFieldValues<float>(first);
        next.Record(256, 0, float.Epsilon, true);
        next.Record(120, -0f, -0f, true);
        next.Record(97, float.Epsilon, 0, false);
        var clean = new NativeFieldValues<float>(next);
        clean.Record(256, 1, 0, false);
        var dry = new NativeFieldValues<float>(clean);
        var returned = new NativeFieldValues<float>(dry);
        returned.Record(64, 0, 1, true);

        Assert.Equal(0f, first.Extra(256));
        Assert.Equal(float.Epsilon, next.Extra(256));
        Assert.Equal(0f, next.Level(256));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Level(120)));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Extra(120)));
        Assert.Equal(float.Epsilon, next.Level(97));
        Assert.Equal(1f, clean.Level(256));
        Assert.Equal(0f, clean.Extra(256));
        Assert.Equal(dry.Length, dry.NextStored(0));
        Assert.Equal(0f, dry.Extra(64));
        Assert.Equal(1f, returned.Extra(64));
        Assert.Equal(returned.Length, returned.NextStored(0));
    }

    [Fact]
    public void IsolatedOverflowDoesNotReserveTheWholeWaterMap()
    {
        const int count = 256 * 256;
        var parent = new NativeFieldValues<(float, float)>(count);
        // Warm both slots before measuring, including the first optional reading.
        var current = new NativeFieldValues<(float, float)>(parent);
        current.Record(0, 0, (0, .1f), true);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 12; i++)
        {
            current = new(current);
            if (i % 2 == 0) current.Record(count - i - 1, 0, (float.Epsilon, .1f), true);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.True(allocated < count * 8, $"Allocated {allocated} bytes for six short overflow pulses");
        Assert.Equal(default, current.Extra(count - 11));
        Assert.Equal(count, current.NextStored(0));
    }

    [Fact]
    public void ASharedDryMapCanRefillEverySiteWithoutChangingItsSiblings()
    {
        const int count = 65537;
        var original = new NativeFieldValues<float>(count);
        var dry = new NativeFieldValues<float>(new NativeFieldValues<float>(original));
        var flood = new NativeFieldValues<float>(dry);
        var spring = new NativeFieldValues<float>(dry);
        for (int i = count - 1; i >= 0; i--) flood.Record(i, i + 1, -(float)0, true);
        spring.Record(0, 1, .5f, true);
        dry.Record(count - 1, .25f, 0, false);
        Assert.Equal(count - 1, dry.NextStored(0));
        Assert.Equal(0, dry.Level(0));
        Assert.Equal(0, spring.Level(count - 1));
        Assert.Equal(.5f, spring.Extra(0));
        Assert.Equal(0, original.Level(count - 1));
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i + 1, flood.Level(i));
            Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(flood.Extra(i)));
        }
    }
}
