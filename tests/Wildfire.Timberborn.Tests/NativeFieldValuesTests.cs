using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFieldValuesTests
{
    [Fact]
    public void FirstRefreshAfterReorderingUsesTheRemainingWetSites()
    {
        const int count = 256 * 256;
        var original = new NativeFieldValues(count);
        // A change of site order can overwrite the entire first attempt.
        for (int i = 0; i < count; i++) original.Replace(i, 1, .25f, .5f);
        for (int i = count - 1; i >= 0; i--) original.Replace(i, 0, 0);
        original.Replace(7, -0f, float.Epsilon, .5f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var next = new NativeFieldValues(original);
        next.Record(8, 1, .25f, float.Epsilon);
        next.Record(count - 1, -0f, float.Epsilon, .25f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(bytes < count * sizeof(float), $"Allocated {bytes} bytes to refresh a shifted bank");
        Assert.Equal(8, next.NextWet(0));
        Assert.Equal(0, next.Overflow(7));
        Assert.Equal(float.Epsilon, next.Overflow(8));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Level(count - 1)));
        Assert.Equal(float.Epsilon, next.Contamination(count - 1));
        Assert.Equal(count, next.NextWet(9));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(original.Level(7)));
        Assert.Equal(float.Epsilon, original.Contamination(7));
        Assert.Equal(.5f, original.Overflow(7));
        Assert.Equal(count, original.NextWet(0));
    }

    [Fact]
    public void ReorderingClearsOldReadingsIncludingContamination()
    {
        var values = new NativeFieldValues(9);
        values.Replace(1, 1, 0.25f, 0.1f);
        values.Replace(1, 0, 0);
        Assert.Equal(0f, values.Level(1));
        Assert.Equal(0f, values.Contamination(1));
        Assert.Equal(0f, values.Overflow(1));
    }

    [Fact]
    public void IndependentRefreshesKeepSignedZerosTraceAmountsAndDryContamination()
    {
        var first = new NativeFieldValues(257);
        var next = new NativeFieldValues(first);
        next.Record(256, 0, float.Epsilon);
        next.Record(120, -0f, -0f);
        next.Record(97, float.Epsilon, 0);
        var clean = new NativeFieldValues(next);
        clean.Record(256, 1, 0);
        var dry = new NativeFieldValues(clean);
        var returned = new NativeFieldValues(dry);
        returned.Record(64, 0, 1);

        Assert.Equal(0f, first.Contamination(256));
        Assert.Equal(float.Epsilon, next.Contamination(256));
        Assert.Equal(0f, next.Level(256));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Level(120)));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Contamination(120)));
        Assert.Equal(float.Epsilon, next.Level(97));
        Assert.Equal(1f, clean.Level(256));
        Assert.Equal(0f, clean.Contamination(256));
        Assert.Equal(dry.Length, dry.NextWet(0));
        Assert.Equal(0f, dry.Contamination(64));
        Assert.Equal(1f, returned.Contamination(64));
        Assert.Equal(returned.Length, returned.NextWet(0));
    }

    [Fact]
    public void WetSearchSkipsDryReadingsInSharedBlocksAndIncludesTheLastPartialBlock()
    {
        const int count = 35;
        var full = new NativeFieldValues(count);
        full.Replace(9, 1, 0);
        full.Replace(23, 1, 0);
        var previous = new NativeFieldValues(full);
        previous.Record(9, 1, 0);
        previous.Record(23, 1, 0);
        var current = new NativeFieldValues(previous);
        current.Record(34, float.Epsilon, 0);
        current.Record(15, 0, 1, 1);
        current.Record(12, .25f, 0);
        current.Record(10, -0f, 0);

        Assert.Equal(9, full.NextWet(0));
        Assert.Equal(23, previous.NextWet(10));
        Assert.Equal(12, current.NextWet(0));
        Assert.Equal(12, current.NextWet(12));
        Assert.Equal(34, current.NextWet(13));
        Assert.Equal(count, current.NextWet(count));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(current.Level(10)));
    }

    [Fact]
    public void OverflowCanMoveIndependentlyOfContaminationAndDepth()
    {
        var first = new NativeFieldValues(1024);
        first.Replace(0, 2, .1f, .5f);
        var second = new NativeFieldValues(first);
        second.Record(0, 2, .1f);
        second.Record(511, 0, 0, -0f);
        second.Record(1023, 0, 0, float.Epsilon);
        var third = new NativeFieldValues(second);
        third.Record(511, 0, .7f);

        Assert.Equal(.5f, first.Overflow(0));
        Assert.Equal(0f, second.Overflow(0));
        Assert.Equal(.1f, second.Contamination(0));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(second.Overflow(511)));
        Assert.Equal(float.Epsilon, second.Overflow(1023));
        Assert.Equal(0f, second.Contamination(1023));
        Assert.Equal(0, BitConverter.SingleToInt32Bits(third.Overflow(511)));
        Assert.Equal(.7f, third.Contamination(511));
        Assert.Equal(0f, third.Overflow(1023));
    }

    [Fact]
    public void IsolatedOverflowDoesNotReserveTheWholeWaterMap()
    {
        const int count = 256 * 256;
        var parent = new NativeFieldValues(count);
        // Warm both slots before measuring, including the first optional reading.
        var current = new NativeFieldValues(parent);
        current.Record(0, 0, 0, .1f);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 12; i++)
        {
            current = new(current);
            if (i % 2 == 0) current.Record(count - i - 1, 0, float.Epsilon, .1f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.True(allocated < count * 8, $"Allocated {allocated} bytes for six short overflow pulses");
        Assert.Equal(0f, current.Contamination(count - 11));
        Assert.Equal(0f, current.Overflow(count - 11));
        Assert.Equal(count, current.NextWet(0));
    }

    [Fact]
    public void AShortRiseAtTheBankDoesNotGrowThreeChannelsToMapSize()
    {
        const int count = 256 * 256;
        var bank = new NativeFieldValues(new NativeFieldValues(count));
        for (int i = 0; i < 16; i++) bank.Record(i * 256, 1, .25f, .5f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var rising = new NativeFieldValues(bank);
        for (int i = 0; i < 20; i++) rising.Record(i * 256, 2, .5f, .25f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        // Include all three block directories and spare space for growth.
        Assert.True(bytes < count * sizeof(float), $"Allocated {bytes} bytes for 20 wet columns");

        Assert.Equal(0, bank.Level(19 * 256));
        Assert.Equal(2, rising.Level(19 * 256));
        Assert.Equal(.5f, rising.Contamination(19 * 256));
        Assert.Equal(.25f, rising.Overflow(19 * 256));
    }

    [Fact]
    public void DelayedContaminationAllocationSurvivesParentAndSiblingExpansion()
    {
        var source = new NativeFieldValues(1024);
        var parent = new NativeFieldValues(source);
        for (int i = 0; i < 8; i++) parent.Record(i, 0, .1f);
        var first = new NativeFieldValues(parent);
        var second = new NativeFieldValues(parent);
        parent.Record(800, 0, .2f);
        first.Record(801, 0, .3f);
        second.Record(1023, 0, .4f);
        Assert.Equal(.1f, parent.Contamination(0));
        Assert.Equal(.2f, parent.Contamination(800));
        Assert.Equal(.3f, first.Contamination(801));
        Assert.Equal(.4f, second.Contamination(1023));
        Assert.Equal(0, first.Contamination(0));
        Assert.Equal(0, first.Contamination(800));
        Assert.Equal(0, second.Contamination(801));
        Assert.Equal(0, parent.Contamination(1023));
    }

    [Fact]
    public void ASharedDryMapCanRefillEverySiteWithoutChangingItsSiblings()
    {
        const int count = 65537;
        var original = new NativeFieldValues(count);
        var dry = new NativeFieldValues(new NativeFieldValues(original));
        var spring = new NativeFieldValues(dry);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var flood = new NativeFieldValues(dry);
        for (int i = count - 1; i >= 0; i--) flood.Record(i, i + 1, -0f, float.Epsilon);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        // Three full maps, with less than one extra map for directories and growth.
        Assert.True(bytes < 4 * count * sizeof(float), $"Allocated {bytes} bytes for a complete flood");
        spring.Record(0, 1, .5f);
        dry.Record(count - 1, .25f, 0);
        Assert.Equal(count - 1, dry.NextWet(0));
        Assert.Equal(0, dry.Level(0));
        Assert.Equal(0, spring.Level(count - 1));
        Assert.Equal(.5f, spring.Contamination(0));
        Assert.Equal(0, original.Level(count - 1));
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i + 1, flood.Level(i));
            Assert.Equal(float.Epsilon, flood.Overflow(i));
            Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(flood.Contamination(i)));
        }
    }

    [Fact]
    public void AContaminatedPoolDoesNotReserveAnOverflowReadingAtEverySite()
    {
        const int count = 16384;
        var field = new NativeFieldValues(count);
        for (int i = 0; i < 3; i++) field = Sample(field);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 12; i++) field = Sample(field);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // Depth and contamination occupy a quarter of the map. Allow
        // layout slack, but not a third full channel of untouched zeros.
        Assert.True(bytes < 12L * (count / 4) * 10, $"Allocated {bytes} bytes");
        Assert.Equal(0.25f, field.Contamination(count / 4 - 1));

        static NativeFieldValues Sample(NativeFieldValues previous)
        {
            var next = new NativeFieldValues(previous);
            for (int i = 0; i < count / 4; i++) next.Record(i, 1, .25f);
            return next;
        }
    }
}
