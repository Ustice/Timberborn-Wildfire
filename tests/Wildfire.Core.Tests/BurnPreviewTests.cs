namespace Wildfire.Core.Tests;

public sealed class BurnPreviewTests
{
    private readonly BurnPreviewTracer _tracer = new();
    private static readonly ushort Dry = PackedCell.Pack(8, 0, 3, 0, 1, 0);

    [Fact]
    public void SkippedTargetsCanStillCarryFireAcrossAnApparentBreak()
    {
        // The wet tree connects the pine to a hot stump. The last tree is isolated.
        var grid = new FireGrid(5, 1, 3);
        ushort[] field = [
            Dry, PackedCell.SetWater(Dry, 1), PackedCell.SetHeat(Dry, 1), 0, Dry,
            0, Dry, 0, 0, 0,
            0, Dry, 0, 0, 0
        ];
        IgnitionFootprint[] selected = [
            new(Guid.NewGuid(), 0, [0]), new(Guid.NewGuid(), 0, [1, 6, 11]),
            new(Guid.NewGuid(), 0, [2]), new(Guid.NewGuid(), 0, [3])
        ];
        var preview = _tracer.Trace(grid, field, selected);
        Assert.Equal(new BurnSite(selected[0].Owner, 0), Assert.Single(preview.Sites));
        Assert.Equal([1, 2, 6, 11], preview.LinkedCells.Order());
        Assert.Equal(2, preview.ConnectedTiles);
        Assert.Equal((1, 1, 1), (preview.Wet, preview.Hot, preview.Empty));

        // Remove the wet base and add a roof above the pine. Even without a
        // second ignition site, the roof still connects the two crowns.
        field[5] = field[10] = Dry;
        field[1] = 0;
        var bridge = _tracer.Trace(grid, field, selected);
        Assert.Equal([5, 6, 10, 11], bridge.LinkedCells.Order());
        Assert.Equal(1, bridge.ConnectedTiles);
        field[5] = 0;
        Assert.Empty(_tracer.Trace(grid, field, selected).LinkedCells);
        Assert.Equal([1, 2, 6, 11], preview.LinkedCells.Order());
    }

    [Fact]
    public void BothEndsOfALargeSelectionShowTheNearestFuelAndStopAtTheBound()
    {
        var field = Enumerable.Repeat(Dry, 256).ToArray();
        IgnitionFootprint[] ends = [new(Guid.NewGuid(), 0, [0]), new(Guid.NewGuid(), 0, [255])];
        var preview = _tracer.Trace(new(256, 1, 1), field, ends);
        var reversed = _tracer.Trace(new(256, 1, 1), field, ends.Reverse());
        Assert.Equal(preview.LinkedCells, reversed.LinkedCells);
        Assert.Equal(PlannedBurn.ConnectedTileLimit, preview.ConnectedTiles);
        Assert.Equal(Enumerable.Range(1, 50).Concat(Enumerable.Range(205, 50)), preview.LinkedCells.Order());
    }

    [Fact]
    public void PreviewMatchesReviewAndIndependentFloodFillAcrossUnevenForests()
    {
        var random = new Random(51903);
        var grid = new FireGrid(9, 8, 4);
        int layer = grid.Width * grid.Height;
        for (int trial = 0; trial < 80; trial++)
        {
            var field = new ushort[grid.CellCount];
            var selected = new List<IgnitionFootprint>();
            var occupied = new HashSet<int>();
            for (int i = 0; i < field.Length; i++)
            {
                if (random.Next(100) < trial)
                {
                    field[i] = random.Next(6) switch
                    {
                        0 => PackedCell.SetHeat(Dry, 1),
                        1 => PackedCell.SetWater(Dry, 1),
                        _ => Dry
                    };
                    occupied.Add(i);
                }
                if (random.Next(16) == 0) selected.Add(new(Guid.NewGuid(), i / layer, [i]));
            }
            var preview = _tracer.Trace(grid, field, selected);
            var review = PlannedBurn.Inspect(grid, Array.AsReadOnly(field), default, selected);
            Assert.Equal(review.Sites, preview.Sites);
            Assert.Equal((review.Wet, review.Hot, review.Empty), (preview.Wet, preview.Hot, preview.Empty));
            var roots = selected.Select(s => s.Cells[0]).Where(i => field[i] == Dry).ToHashSet();
            var seen = roots.ToHashSet();
            var queue = new Queue<int>(roots);
            while (queue.TryDequeue(out int i))
            {
                var (x, y, z) = grid.FromIndex(i);
                foreach (int j in occupied)
                {
                    var (u, v, w) = grid.FromIndex(j);
                    int distance = Math.Max(Math.Abs(u - x), Math.Abs(v - y)) + Math.Abs(w - z);
                    if (distance == 1 && seen.Add(j)) queue.Enqueue(j);
                }
            }
            Assert.Equal(seen.Except(roots).Order(), preview.LinkedCells.Order());
            Assert.Equal(seen.Select(i => i % layer).Except(roots.Select(i => i % layer)).Count(), preview.ConnectedTiles);
            Assert.Equal(review.ConnectedTiles, preview.ConnectedTiles);
        }
    }
}
