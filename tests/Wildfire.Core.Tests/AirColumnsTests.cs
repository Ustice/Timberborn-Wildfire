namespace Wildfire.Core.Tests;

public sealed class AirColumnsTests
{
    private static bool Open(int x, int y, int z) => false;
    private static uint Smoke(byte density, byte pollution) =>
        new WildfireTransportFieldState(0, density, pollution, 0, 0, false).Pack();

    [Fact]
    public void AirLayersKeepThePairFromTheChosenCellAndClearOnSwitch()
    {
        var view = new FieldColumns();
        var grid = new FireGrid(1, 1, 5);
        uint[] air = [Smoke(6, 0), Smoke(1, 5), Smoke(6, 1), Smoke(2, 5), Smoke(7, 7)];
        view.SampleAir(grid, air, 3, Open, FieldLayer.Smoke);
        Assert.Equal(new FieldColumns.Reading(0, 0, 2, 6, 6, 1), Assert.Single(view.Readings));
        view.SampleAir(grid, air, 3, Open, FieldLayer.Contamination);
        Assert.Equal(new FieldColumns.Reading(0, 0, 3, 5, 2, 5), Assert.Single(view.Readings));
        view.SampleAir(grid, air, int.MaxValue, (_, _, z) => z >= 3, FieldLayer.Contamination);
        Assert.Equal(1, view.PeakCellIndex);
        view.SampleAir(grid, air, 0, Open, FieldLayer.Contamination);
        Assert.Empty(view.Readings);
        Assert.Null(view.PeakCellIndex);
        view.SampleHeat(grid, [0, 0, 0, 0, PackedCell.SetHeat(0, 14)], 4, Open);
        Assert.Equal(new FieldColumns.Reading(0, 0, 4, 14), Assert.Single(view.Readings));
        view.SampleAir(grid, air, -1, Open, FieldLayer.Smoke);
        Assert.Equal(0, view.ValueAt(0, 0));
    }

    [Fact]
    public void JointMapRetainsBothHeightsAndClearsOnlyHiddenReadings()
    {
        var smoke = new FieldColumns();
        var taint = new FieldColumns();
        var grid = new FireGrid(2, 1, 3);
        uint[] field = [Smoke(1, 5), Smoke(4, 0), Smoke(6, 0), Smoke(7, 2), Smoke(7, 7), 0];
        smoke.SampleAir(grid, field, 2, (x, _, z) => x == 0 && z == 2, taint);
        Assert.Equal(new FieldColumns.Reading(0, 0, 1, 6, 6, 0), smoke.ReadingAt(0, 0));
        Assert.Equal(new FieldColumns.Reading(0, 0, 0, 5, 1, 5), taint.ReadingAt(0, 0));
        Assert.Equal(3, smoke.PeakCellIndex);
        Assert.Equal(0, taint.PeakCellIndex);
        smoke.SampleAir(grid, field, 0, Open, taint);
        Assert.Null(taint.ReadingAt(1, 0));
        Assert.Equal(4, smoke.ValueAt(1, 0));
        smoke.SampleAir(grid, field, -1, Open, taint);
        Assert.Null(smoke.ReadingAt(0, 0));
        Assert.Null(taint.PeakCellIndex);
        Assert.Throws<ArgumentException>(() => smoke.SampleAir(grid, field, 1, Open, smoke));
    }

    [Fact]
    public void PairedMapsCheckTerrainOnceWhenEitherPeakCanChange()
    {
        var smoke = new FieldColumns();
        var taint = new FieldColumns();
        uint[] field = [Smoke(6, 2), Smoke(2, 6), Smoke(5, 3), Smoke(7, 7), Smoke(6, 0), Smoke(1, 6)];
        List<int> visits = [];
        smoke.SampleAir(new(1, 1, 6), field, 5, (_, _, z) =>
        {
            visits.Add(z);
            return z == 3;
        }, taint);

        Assert.Equal(new[] { 0, 1, 3, 4, 5 }, visits);
        Assert.Equal(new FieldColumns.Reading(0, 0, 4, 6, 6, 0), Assert.Single(smoke.Readings));
        Assert.Equal(new FieldColumns.Reading(0, 0, 5, 6, 1, 6), Assert.Single(taint.Readings));
        Assert.Equal(4, smoke.PeakCellIndex);
        Assert.Equal(5, taint.PeakCellIndex);
    }

    [Fact]
    public void SteamAshAndStaleTracerBitsNeverRegisterAsSmoke()
    {
        var view = new FieldColumns();
        uint[] transport = [new WildfireTransportFieldState(7, 0, 7, 3, 7, true).Pack(), 7, 0];
        foreach (var mode in new[] { FieldLayer.Smoke, FieldLayer.Contamination })
        {
            view.SampleAir(new(3, 1, 1), transport, 0, Open, mode);
            Assert.Empty(view.Readings);
        }
        Assert.Throws<ArgumentException>(() => view.SampleAir(new(4, 1, 1), transport, 0, Open, FieldLayer.Smoke));
    }

    [Fact]
    public void PackedScansMatchIndependentCutawaysIncludingOddLengthFields()
    {
        var random = new Random(59207);
        var view = new FieldColumns();
        bool Buried(int x, int y, int z) => z < (x + y) % 3;
        for (int width = 1; width <= 8; width++)
        {
            var grid = new FireGrid(width, 5, 5);
            var heat = Enumerable.Range(0, grid.CellCount).Select(_ => (ushort)random.Next(65536)).ToArray();
            var air = Enumerable.Range(0, grid.CellCount).Select(_ => (uint)random.Next(65536)).ToArray();
            foreach (var layer in Enum.GetValues<FieldLayer>())
            foreach (int top in new[] { 0, 1, 2, 4, 10 })
            foreach (bool wrap in new[] { false, true })
            {
                if (layer == FieldLayer.Heat)
                    view.SampleHeat(grid, wrap ? Array.AsReadOnly(heat) : heat, top, Buried);
                else if (layer == FieldLayer.Fire)
                    view.SampleFire(grid, wrap ? Array.AsReadOnly(heat) : heat, top, Buried);
                else
                    view.SampleAir(grid, wrap ? Array.AsReadOnly(air) : air, top, Buried, layer);
                var expected = new Dictionary<(int, int), (int Value, int Cell)>();
                for (int i = 0; i < grid.CellCount; i++)
                {
                    var (x, y, z) = grid.FromIndex(i);
                    if (z > top || Buried(x, y, z)) continue;
                    int smoke = (int)(air[i] >> 3) & 7;
                    int value = layer switch
                    {
                        FieldLayer.Heat => (heat[i] >> 4) & 15,
                        FieldLayer.Fire => (heat[i] & 15) != 0 ? heat[i] >> 13 : 0,
                        FieldLayer.Smoke => smoke,
                        _ => smoke == 0 ? 0 : (int)(air[i] >> 6) & 7
                    };
                    if (value > 0 && value >= expected.GetValueOrDefault((x, y)).Value)
                        expected[(x, y)] = (value, i);
                }
                Assert.Equal(expected.Count, view.Readings.Count);
                Assert.Equal(expected.Values.DefaultIfEmpty().Max().Value, view.Peak);
                Assert.Equal(expected.Values.OrderDescending().Select(pair => (int?)pair.Cell).FirstOrDefault(), view.PeakCellIndex);
                foreach (var reading in view.Readings)
                    Assert.Equal(expected[(reading.X, reading.Y)], (view.ValueAt(reading.X, reading.Y),
                        grid.ToIndex(reading.X, reading.Y, reading.Z)));
            }
        }
    }
}
