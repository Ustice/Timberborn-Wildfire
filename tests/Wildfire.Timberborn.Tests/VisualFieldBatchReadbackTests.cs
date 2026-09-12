using System.Runtime.InteropServices;
using Wildfire.Core;
using Wildfire.Timberborn.Visuals;
using Xunit;

namespace Wildfire.Timberborn.Tests;

public sealed class VisualFieldBatchReadbackTests
{
    [Fact]
    public void TwoReadsPreserveRequestedOrderDuplicatesAndEveryExposureChannel()
    {
        Assert.Equal(16, Marshal.SizeOf<TimberbornVisualFieldValues>());
        TimberbornVisualFieldValues[] visual = Enumerable.Range(0, 20).Select(i => new TimberbornVisualFieldValues(i / 20f, i / 30f, i / 40f, i / 50f)).ToArray();
        uint[] transport = Enumerable.Range(0, 20).Select(i => new WildfireTransportFieldState(
            (byte)(i % 8), 4, (byte)(i % 7), 2, (byte)(i % 6), i % 2 == 0).Pack()).ToArray();
        int[] indices = [15, 2, 15, 8];
        int visualReads = 0, transportReads = 0;
        void ReadVisual(TimberbornVisualFieldValues[] destination, int start)
        {
            visualReads++;
            Assert.Equal(2, start);
            Assert.Equal(14, destination.Length);
            Array.Copy(visual, start, destination, 0, destination.Length);
        }
        void ReadTransport(uint[] destination, int start)
        {
            transportReads++;
            Array.Copy(transport, start, destination, 0, destination.Length);
        }
        var samples = TimberbornComputeBufferVisualFieldDataReader.ReadBatch(indices, 42, ReadVisual, ReadTransport);
        Assert.Equal(1, visualReads);
        Assert.Equal(1, transportReads);
        Assert.Equal(indices, samples.Select(x => x.CellIndex));
        for (int i = 0; i < indices.Length; i++)
        {
            var cell = indices[i];
            var atmospheric = WildfireTransportFieldState.Unpack(transport[cell]);
            Assert.Equal(new TimberbornGpuVisualFieldSample(cell, 42,
                visual[cell].Fire, visual[cell].Smoke, visual[cell].Ash, visual[cell].Visibility,
                atmospheric.Steam / 7f, atmospheric.Smoke / 7f,
                atmospheric.SmokeContamination / 7f, atmospheric.AshContamination / 7f,
                atmospheric.Source), samples[i]);
        }
        visual[15] = new TimberbornVisualFieldValues(.9f, .8f, .7f, .6f);
        transport[15] = 0;
        var next = TimberbornComputeBufferVisualFieldDataReader.ReadBatch(indices, 43, ReadVisual, ReadTransport);
        Assert.Equal(.9f, next[0].Fire);
        Assert.Equal(0, next[0].SmokeContamination);
        Assert.Equal((uint)43, next[0].Tick);
        Assert.Equal(samples[0], samples[2]); // Previous returned samples remain immutable.
        Assert.NotEqual(samples[0], next[0]);
    }

    [Fact]
    public void EmptyRequestDoesNotReadAndMissingTransportRetainsVisualValues()
    {
        var empty = TimberbornComputeBufferVisualFieldDataReader.ReadBatch([], 1,
            (_, _) => throw new Exception("Unexpected read"), null);
        Assert.Empty(empty);
        var samples = TimberbornComputeBufferVisualFieldDataReader.ReadBatch([9], 1,
            (values, start) => { Assert.Equal(9, start); values[0] = new TimberbornVisualFieldValues(.4f, .5f, .6f, .7f); }, null);
        Assert.Equal(new TimberbornGpuVisualFieldSample(9, 1, .4f, .5f, .6f, .7f), samples[0]);
    }
}
