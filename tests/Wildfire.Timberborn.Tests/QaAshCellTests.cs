using Wildfire.Core;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Tests;

public sealed class QaAshCellTests
{
    [Fact]
    public void CellProbeReportsTheLiveWordAndTheSeparateAshIndexWithoutSaving()
    {
        var source = new Inspector();
        var system = new TimberbornFireSystem(source);
        var ash = new TimberbornAshFieldService();
        ash.SyncFromTransportFields(1, [0, 0, 0, 0, 0, new WildfireTransportFieldState(0, 0, 0, 1, 0, false).Pack()]);
        var live = new WildfireTransportFieldState(2, 3, 4, 2, 6, true);
        source.Word = live.Pack();

        var result = TimberbornQaAshCellProbe.Inspect(system, ash.Entries, 5);
        Assert.Equal(new TimberbornQaAshCellProbeResult(
            5, true, 1, 0, 1, live.Pack(), 2, 3, 4, 2, 6, true, true, 1, "Fertile"), result);
        Assert.Equal(5, Assert.Single(source.Queries));
        Assert.Equal(0, source.Captures);
        Assert.Null(system.ActiveQa);
    }

    [Fact]
    public void AbsentOrInvalidCellsDoNotStartAnInspection()
    {
        var source = new Inspector();
        var system = new TimberbornFireSystem(source);
        var entries = new TimberbornAshFieldService().Entries;
        foreach (int cell in new[] { -1, 8 })
            Assert.Equal(NullTimberbornQaAshCellProbe.Instance.InspectAshCell(cell),
                TimberbornQaAshCellProbe.Inspect(system, entries, cell));
        Assert.False(TimberbornQaAshCellProbe.Inspect(null, entries, 0).IsValid);
        Assert.Empty(source.Queries);
        Assert.Equal(0, source.Captures);
    }

    [Fact]
    public void SnapshotOnlyBackendsStillDistinguishMissingTransportFromCleanAir()
    {
        var source = new SnapshotOnly();
        var system = new TimberbornFireSystem(source);
        var entries = new TimberbornAshFieldService().Entries;
        Assert.False(TimberbornQaAshCellProbe.Inspect(system, entries, 1).IsValid);
        var clear = TimberbornQaAshCellProbe.Inspect(system, entries, 0);
        Assert.True(clear.IsValid);
        Assert.Equal(0u, clear.PackedTransport);
        Assert.False(clear.ReadModelPresent);
        Assert.Equal(2, source.Captures);
    }

    private sealed class Inspector : SnapshotOnly, ITimberbornTransportCellInspector
    {
        internal uint Word;
        internal List<int> Queries { get; } = [];
        public uint InspectTransportCell(int cellIndex)
        {
            Queries.Add(cellIndex);
            return Word;
        }
    }

    private class SnapshotOnly : IGpuFireSimulator, ITimberbornFireSimPersistenceState
    {
        internal int Captures;
        public int Width => 2;
        public int Height => 2;
        public int Depth => 2;
        public TimberbornFireSimPersistenceSnapshot CaptureFireSimState()
        {
            Captures++;
            return new(Width, Height, Depth, 0, new ushort[8], [0]);
        }

        public void RestoreFireSimState(TimberbornFireSimPersistenceSnapshot snapshot) => throw new NotSupportedException();
        public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
        public GpuFireStepResult Tick() => throw new NotSupportedException();
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();
    }
}
