using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBodyOrderTests
{
    private sealed record Row(int Id, int Tick);
    private static int Compare(Row a, Row b) => a.Id.CompareTo(b.Id);

    [Fact]
    public void UnchangedPositionsKeepOnlyThePermutation()
    {
        List<Row> original = [new(7, 1), new(3, 1), new(6, 1)];
        var (prior, order) = NativeBodyOrder.Sort(original, Compare);
        var current = original.Select(r => r with { Tick = 2 }).ToList();
        var (result, next) = order.Rebuild(current, prior, null, Compare);
        Assert.Same(order, next);
        Assert.All(prior, row => Assert.Equal(1, row.Tick));
        Verify(current, result, next);
    }

    [Fact]
    public void LateRebuildKeepsRefreshedOwnersInNativeOrderWithoutChangingPublishedFacts()
    {
        List<Row> original = [new(7, 1), new(3, 1), new(6, 1), new(4, 1)];
        var (published, order) = NativeBodyOrder.Sort(original, Compare);
        var working = new NativeCheckBuffer<Row>().CopyForRefresh(published);
        // The first native read refreshes the last Guid slot. The third
        // owner disappears before the capture can use that refresh.
        var refreshed = new Row(7, 2);
        working[order.ReadOrder[0]] = refreshed;
        List<Row> current = [refreshed, original[1], original[3], new(2, 2)];
        var alignment = new NativeBodyAlignment(order.ReadOrder);
        for (int i = 0; i < 3; i++)
        {
            int slot = alignment.Find(i, working, current[i], static row => row);
            Assert.Equal(i < 2 ? i : 3, order.NativePositions[slot]);
            alignment.Confirm(i, slot);
        }

        var (result, next) = order.Rebuild(current, working, alignment, Compare);
        Verify(current, result, next);
        Assert.Same(refreshed, result[^1]);
        Verify(original, published, order);
    }

    [Theory]
    [InlineData(5000, 10)]
    [InlineData(-1, 20)]
    public void HarvestAndPlantingAvoidComparingEverySurvivor(int arrival, int limit)
    {
        var original = Enumerable.Range(0, 4100).Select(i => new Row((i * 17) % 4100, 1)).ToList();
        var (prior, order) = NativeBodyOrder.Sort(original, Compare);
        var rows = original.Skip(1).ToList();
        rows.Add(new(arrival, 2));
        var alignment = new NativeBodyAlignment(order.ReadOrder);
        for (int i = 0; i < rows.Count - 1; i++)
            alignment.Confirm(i, alignment.Find(i, prior, rows[i], static row => row));

        int comparisons = 0;
        var (result, next) = order.Rebuild(rows, prior, alignment, (a, b) => { comparisons++; return Compare(a, b); });
        Assert.True(comparisons < limit, $"Compared {comparisons} owner pairs.");
        Verify(rows, result, next);
        Verify(original, prior, order);
    }

    [Fact]
    public void ChangingNativePositionsKeepCurrentFactsInOwnerOrder()
    {
        var random = new Random(455);
        var (prior, order) = NativeBodyOrder.Sort(new List<Row>(), Compare);
        List<Row> rows = [];
        for (int tick = 0; tick < 100; tick++)
        {
            if (tick % 19 == 0) rows.Clear();
            if (rows.Count > 0) rows.RemoveAt(random.Next(rows.Count));
            for (int n = random.Next(6); n > 0; n--)
                rows.Insert(random.Next(rows.Count + 1), new(random.Next(64), tick));
            if (tick % 7 == 0) rows.Reverse();
            var alignment = new NativeBodyAlignment(order.ReadOrder);
            for (int i = 0; i < rows.Count; i++)
            {
                int slot = alignment.Find(i, prior, rows[i], static row => row);
                if (slot >= 0 && random.Next(3) != 0) alignment.Confirm(i, slot);
                else rows[i] = rows[i] with { Tick = tick };
            }
            (prior, order) = order.Rebuild(rows, prior, alignment, Compare);
            Verify(rows, prior, order);
        }
    }

    private static void Verify(List<Row> rows, Row[] sorted, NativeBodyOrder order)
    {
        // Preserve duplicates for rejection by the world constructor.
        Assert.Equal(rows.Select(r => r.Id).Order(), sorted.Select(r => r.Id));
        for (int i = 0; i < rows.Count; i++)
        {
            int slot = order.ReadOrder[i];
            Assert.Same(rows[i], sorted[slot]);
            Assert.Equal(i, order.NativePositions[slot]);
        }
    }
}
