using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class FieldReadingsTests
{
    [Theory]
    [InlineData(4 * ushort.MaxValue)]
    [InlineData(4 * ushort.MaxValue + 1)]
    [InlineData(8 * ushort.MaxValue + 1)]
    public void AFullFloodCanReachEverySiteAfterAnEmptyReading(int count)
    {
        var dry = new FieldReadings(count).NextLayout.Allocate();
        var flood = dry.NextLayout.Allocate();
        for (int i = count - 1; i >= 0; i--) flood[i] = i + 1;

        Assert.Equal(count, dry.NextNonzero(0));
        for (int i = 0; i < count; i++)
            if (flood[i] != i + 1) Assert.Fail($"Incorrect reading at {i} of {count}");
        Assert.Equal(count - 1, flood.NextNonzero(count - 1));
        Assert.Equal(count, flood.NextNonzero(count));
    }

    [Fact]
    public void ScatteredWetSitesReserveFourSlotsEachOnAnOrdinaryMap()
    {
        const int count = 256 * 256;
        var bank = new FieldReadings(count).NextLayout.Allocate();
        for (int i = 0; i < count; i += 16) bank[i] = 1;
        Assert.Equal(count / 4, bank.ReservedSlots);
    }

    [Fact]
    public void SiblingCapturesCanExtendTheSameLayoutWithoutLeakingReadings()
    {
        var parent = new FieldReadings(1024).NextLayout.Allocate();
        for (int i = 8; i < 16; i++) parent[i] = 1;
        var left = parent.NextLayout.Allocate();
        var right = parent.NextLayout.Allocate();
        left[0] = 2;
        right[1023] = 3;
        parent[99] = 4;
        Assert.Equal(8, parent.NextNonzero(0));
        Assert.Equal(1023, right.NextNonzero(0));
        Assert.Equal(12, right.ReservedSlots);
        Assert.Equal(0, left.NextNonzero(0));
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
        var original = new FieldReadings(count);
        for (int i = 0; i < count; i++) original[i] = -i;
        var dry = original.NextLayout.Allocate();
        var partial = dry.NextLayout.Allocate();
        var order = Enumerable.Range(0, count).ToArray();
        new Random(42).Shuffle(order);
        foreach (int i in order)
            if (i % 41 == 0) partial[i] = i + 1;
        var flooded = partial.NextLayout.Allocate();
        foreach (int i in order) flooded[i] = i + 2;
        var drained = flooded.NextLayout.Allocate();
        Assert.Equal(count, drained.Length);
        // The first dry snapshot after a flood is still dense. Only the
        // next one can skip every block using the observed occupancy.
        Assert.Equal(count, drained.ReservedSlots);
        Assert.Equal(count, drained.NextNonzero(0));
        Assert.Equal(0, drained.NextLayout.Allocate().ReservedSlots);
        var stored = new List<int>();
        for (int i = partial.NextNonzero(0); i < count; i = partial.NextNonzero(i + 1))
            stored.Add(i);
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

    [Fact]
    public void AStableScatteredShoreDoesNotRebuildTheMapDirectoryOnEveryRead()
    {
        const int length = 256 * 256;
        var field = new FieldReadings(length);
        for (int pass = 0; pass < 4; pass++) field = Shore(field, pass);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int pass = 4; pass < 16; pass++) field = Shore(field, pass);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // Twelve sets of 128 scattered four-float blocks fit comfortably
        // inside four full slot directories, even with layout slack.
        Assert.True(bytes < 4 * (length / 4) * sizeof(ushort), $"Allocated {bytes} bytes");
        Assert.Equal(15f, field[0]);
        Assert.Equal(0f, field[1]);
        Assert.Equal(15f, field[length - 512]);

        static FieldReadings Shore(FieldReadings previous, int depth)
        {
            var next = previous.NextLayout.Allocate();
            for (int i = 0; i < next.Length; i += 512) next[i] = depth;
            return next;
        }
    }

    [Fact]
    public void AMovingReadingCannotLeaveAnEntireTrailOfReservedBlocks()
    {
        var field = new FieldReadings(4096).NextLayout.Allocate();
        for (int i = 0; i < field.Length; i += 32)
        {
            field = field.NextLayout.Allocate();
            field[i] = 1;
        }
        Assert.True(field.ReservedSlots < 64 * 4);
        Assert.Equal(4064, field.NextNonzero(0));
        Assert.Equal(0, field[0]);
        Assert.Equal(1, field[4064]);
    }

    [Fact]
    public void ADrainedFieldDropsUnusedBlocksWithoutChangingOlderViews()
    {
        var wet = new FieldReadings(4096).NextLayout.Allocate();
        for (int i = 0; i < wet.Length; i += 32) wet[i] = 1;
        var shallow = wet.NextLayout.Allocate();
        shallow[4064] = 3;
        var packed = shallow.NextLayout.Allocate();
        packed[4064] = 4;
        Assert.Equal(4, packed.ReservedSlots);
        Assert.Equal(4064, packed.NextNonzero(0));
        Assert.Equal(0, packed[0]);
        Assert.Equal(1, wet[0]);
        Assert.Equal(3, shallow[4064]);
        Assert.Equal(4, packed[4064]);
    }
}
