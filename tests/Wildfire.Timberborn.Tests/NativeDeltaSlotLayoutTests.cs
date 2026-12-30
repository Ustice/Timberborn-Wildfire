using System.Reflection;
using System.Runtime.InteropServices;
using Wildfire.Core;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeDeltaSlotLayoutTests
{
    [Fact]
    public void PrefetchFitsSmallBuffersAndLeavesLargerBatchesReadable()
    {
        const int stride = FireSimGpuProtocol.DeltaStrideBytes;
        Assert.Equal(17 * stride, TimberbornComputeFireSimulator.DeltaPrefixBytes(17));
        Assert.Equal(2048 * stride, TimberbornComputeFireSimulator.DeltaPrefixBytes(2048));
        Assert.Equal(2048 * stride, TimberbornComputeFireSimulator.DeltaPrefixBytes(4096));
        Assert.Equal(2049, TimberbornComputeFireSimulator.CheckedDeltaCount(2049, 4096));
    }

    [Fact]
    public void CountIsBoundedByTheAppendBufferEvenWhenOnlyTheFirstRowsWereRequested()
    {
        const int capacity = 1024;
        foreach (uint n in new uint[] { 0, 1, 16, 17, capacity })
            Assert.Equal((int)n, TimberbornComputeFireSimulator.CheckedDeltaCount(n, capacity));
        Assert.Throws<InvalidOperationException>(() => TimberbornComputeFireSimulator.CheckedDeltaCount(capacity + 1, capacity));
        Assert.Throws<InvalidOperationException>(() => TimberbornComputeFireSimulator.CheckedDeltaCount(uint.MaxValue, capacity));
    }

    [Fact]
    public void NativeReadbackStructUsesFiveExplicitWordsWithSlotAtByteSixteen()
    {
        using var native = new NativeManagedTestContext();
        var type = native.LoadMod().GetType("Wildfire.Timberborn.Simulation.TimberbornComputeFireSimulator")!
            .GetNestedType("GpuCellDelta", BindingFlags.NonPublic)!;
        Assert.Equal(20, Marshal.SizeOf(type));
        Assert.Equal(FireSimGpuProtocol.DeltaStrideBytes, Marshal.SizeOf(type));
        Assert.Equal(12, Marshal.OffsetOf(type, "TargetId").ToInt32());
        Assert.Equal(16, Marshal.OffsetOf(type, "SlotId").ToInt32());
    }
}
