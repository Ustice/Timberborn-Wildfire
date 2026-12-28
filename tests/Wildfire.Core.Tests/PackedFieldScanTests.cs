namespace Wildfire.Core.Tests;

public sealed class PackedFieldScanTests
{
    [Fact]
    public void AshSearchAgreesWithUnpackForEveryWordAndForOffsetViews()
    {
        var packed = Enumerable.Range(0, 65536).Select(n => (uint)n | 0xffff0000u).ToArray();
        for (int offset = 0; offset <= 1; offset++)
        {
            var view = packed.AsSpan(offset);
            int expected = -1;
            for (int i = view.Length - 1; i >= 0; --i)
            {
                if (WildfireTransportFieldState.Unpack(view[i]).Ash > 0) expected = i;
                Assert.Equal(expected, WildfireTransportFieldState.FindAsh(view, i));
            }
        }
        Assert.Equal(-1, WildfireTransportFieldState.FindAsh([], 0));
        Assert.Equal(-1, WildfireTransportFieldState.FindAsh(packed, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => WildfireTransportFieldState.FindAsh(packed, -1));
    }

    [Fact]
    public void IsolatedHitsSurviveEveryPositionInTheLastBlock()
    {
        for (int length = 96; length < 160; length++)
        {
            // Spent flames on either side of a log cannot set it alight.
            var cells = Enumerable.Repeat((ushort)0x1f0f, length).ToArray();
            cells[40] = 0xe000;
            cells[42] = 0xe000;
            cells[^1] = 0xe001;
            var air = Enumerable.Repeat(0xfffff1ffu, length).ToArray();
            air[^1] = 1u << 9;
            for (int start = 0; start <= length; start++)
            {
                int expected = start == length ? -1 : length - 1;
                Assert.Equal(expected, PackedCell.FindBurningFuel(cells, start));
                Assert.Equal(expected, WildfireTransportFieldState.FindAsh(air, start));
            }
        }
    }

    [Fact]
    public void SparseCutawaysMatchScalarReadsIncludingBuriedCellsAndHiddenFlames()
    {
        var grid = new FireGrid(19, 7, 11);
        var cells = Enumerable.Repeat((ushort)0x1f0f, grid.CellCount).ToArray();
        var air = Enumerable.Repeat(0xffffffc7u, grid.CellCount).ToArray();
        foreach (int i in new[] { 0, 35, 67, 68, 127, 132, 133, 512, 1011, cells.Length - 1 })
        {
            cells[i] = PackedCell.Pack(5, i % 15 + 1, 0, 0, 0, 1);
            air[i] = new WildfireTransportFieldState(0, 4, (byte)(i % 8), 0, 0, false).Pack();
        }
        cells[35] = PackedCell.SetHeat(cells[35], 0);
        static bool Buried(int x, int y, int z) => (x + y + z) % 5 == 0;
        var fast = new FieldColumns();
        var reference = new FieldColumns();
        var background = new FieldColumns();
        var markers = new FieldColumns();
        var slowCells = Array.AsReadOnly(cells);
        var slowAir = Array.AsReadOnly(air);
        for (int top = -1; top <= grid.Depth; top++)
        {
            background.SampleHeat(grid, cells, top, Buried, markers);
            fast.SampleHeat(grid, cells, top, Buried);
            reference.SampleHeat(grid, slowCells, top, Buried);
            Compare(background);
            fast.SampleFire(grid, cells, top, Buried);
            reference.SampleFire(grid, slowCells, top, Buried);
            Compare(markers);
            background.SampleAir(grid, air, top, Buried, markers);
            foreach (var layer in new[] { FieldLayer.Smoke, FieldLayer.Contamination })
            {
                fast.SampleAir(grid, air, top, Buried, layer);
                reference.SampleAir(grid, slowAir, top, Buried, layer);
                Compare(layer == FieldLayer.Smoke ? background : markers);
            }
        }

        void Compare(FieldColumns paired)
        {
            foreach (var map in new[] { fast, paired })
            {
                Assert.Equal(reference.Readings, map.Readings);
                Assert.Equal(reference.PeakCellIndex, map.PeakCellIndex);
                Assert.Equal(reference.FireAboveCutaway, map.FireAboveCutaway);
            }
        }
    }
}
