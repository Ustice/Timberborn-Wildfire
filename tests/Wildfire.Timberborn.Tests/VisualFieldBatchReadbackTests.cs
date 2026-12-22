using System.Runtime.InteropServices;
using Wildfire.Core;
using Wildfire.Timberborn.Visuals;
using Xunit;

namespace Wildfire.Timberborn.Tests;

public sealed class VisualFieldBatchReadbackTests
{
    [Fact]
    public void FailedLargeRangeReadCannotLeakScratchValuesIntoTheNextResult()
    {
        int[] indices = [0, 262143];
        static void ReadVisual(TimberbornVisualFieldValues[] values, int start, int count)
        {
            Assert.Equal(0, start);
            Array.Fill(values, new TimberbornVisualFieldValues(.25f, .5f, .75f, 1), 0, count);
        }
        static void ReadTransport(uint[] values, int start, int count) => Array.Clear(values, 0, count);
        var failure = new ApplicationException("transport read failed after writing scratch");
        Assert.Same(failure, Assert.Throws<ApplicationException>(() =>
            TimberbornComputeBufferVisualFieldDataReader.ReadBatch(indices, 1, ReadVisual,
                (values, _, count) => { Array.Fill(values, uint.MaxValue, 0, count); throw failure; })));
        var samples = TimberbornComputeBufferVisualFieldDataReader.ReadBatch(indices, 2, ReadVisual, ReadTransport);
        Assert.Equal(.25f, samples[1].Fire);
        Assert.Equal(0f, samples[1].AtmosphericSmoke);
        Assert.Equal(0f, samples[1].SmokeContamination);
        Assert.Equal(2u, samples[1].Tick);
    }

    [Fact]
    public void TwoReadsPreserveRequestedOrderDuplicatesAndEveryExposureChannel()
    {
        Assert.Equal(16, Marshal.SizeOf<TimberbornVisualFieldValues>());
        TimberbornVisualFieldValues[] visual = Enumerable.Range(0, 20).Select(i => new TimberbornVisualFieldValues(i / 20f, i / 30f, i / 40f, i / 50f)).ToArray();
        var fields = Enumerable.Range(0, 20).Select(i => new WildfireTransportFieldState(
            (byte)(i % 8), 4, (byte)(i % 7), 2, (byte)(i % 6), i % 2 == 0)).ToArray();
        var transport = fields.Select(field => field.Pack()).ToArray();
        int[] indices = [15, 2, 15, 8];
        int visualReads = 0, transportReads = 0;
        void ReadVisual(TimberbornVisualFieldValues[] destination, int start, int count)
        {
            visualReads++;
            Assert.Equal(2, start);
            Assert.Equal(14, count);
            Assert.True(destination.Length >= count);
            Array.Copy(visual, start, destination, 0, count);
        }
        void ReadTransport(uint[] destination, int start, int count)
        {
            transportReads++;
            Array.Copy(transport, start, destination, 0, count);
        }
        var samples = TimberbornComputeBufferVisualFieldDataReader.ReadBatch(indices, 42, ReadVisual, ReadTransport);
        Assert.Equal(1, visualReads);
        Assert.Equal(1, transportReads);
        Assert.Equal(indices, samples.Select(x => x.CellIndex));
        for (int i = 0; i < indices.Length; i++)
        {
            var cell = indices[i];
            var atmospheric = fields[cell];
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
            (_, _, _) => throw new Exception("Unexpected read"), null);
        Assert.Empty(empty);
        var samples = TimberbornComputeBufferVisualFieldDataReader.ReadBatch([9], 1,
            (values, start, count) => { Assert.Equal(9, start); Assert.Equal(1, count); values[0] = new TimberbornVisualFieldValues(.4f, .5f, .6f, .7f); }, null);
        Assert.Equal(new TimberbornGpuVisualFieldSample(9, 1, .4f, .5f, .6f, .7f), samples[0]);
    }
}
