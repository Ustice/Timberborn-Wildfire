using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerPlotsTests
{
    [Fact]
    public void RemoteMarksCannotReorderVisitsOrCombineStackedFields()
    {
        var grid = new FireGrid(8, 8, 2);
        var tiles = new HashSet<Vector3Int>
        {
            new(3, 2, 1), new(5, 1, 0), new(0, 0, 0), new(-1, 1, 0),
            new(8, 0, 0), new(0, 8, 0), new(0, 0, 2)
        }.AsReadOnlyHashSet();
        var orders = new FertilizerOrders();
        var plots = new FertilizerPlots(orders);
        orders.Add(83, maintain: true);
        orders.Add(19); // Directly under the marked terrace, outside the outline.
        orders.Add(13);
        orders.Add(0, maintain: true);
        orders.Add(grid.CellCount);
        int[] expected = [0, 13, 83];
        Assert.Equal(expected, plots.InRange(grid, tiles));
        for (int cell = 0; cell < grid.CellCount; cell++) orders.Add(cell);
        Assert.Equal(expected, plots.InRange(grid, tiles));

        using var delivery = orders.TryClaim(0)!;
        delivery.Complete();
        using var legacy = orders.TryClaim(13)!;
        legacy.Complete();
        Assert.Equal(new[] { 0, 83 }, plots.InRange(grid, tiles));
    }

    [Fact]
    public void SameSizeEditsAndReroutedPathsRefreshOnlyTheAffectedWorkplace()
    {
        var grid = new FireGrid(4, 4, 2);
        var orders = new FertilizerOrders();
        var west = new FertilizerPlots(orders);
        var east = new FertilizerPlots(orders);
        var outline = new HashSet<Vector3Int> { new(0, 0, 0), new(1, 0, 0) };
        var a = outline.AsReadOnlyHashSet();
        var b = new HashSet<Vector3Int> { new(1, 0, 0), new(2, 0, 0) }.AsReadOnlyHashSet();
        orders.Add(0);
        orders.Add(2);
        Assert.Equal(0, Assert.Single(west.InRange(grid, a)));
        Assert.Equal(2, Assert.Single(east.InRange(grid, b)));
        orders.Remove(0);
        orders.Add(1);
        Assert.Equal(1, Assert.Single(west.InRange(grid, a)));
        Assert.Equal(new[] { 1, 2 }, east.InRange(grid, b));

        outline.Remove(new(1, 0, 0));
        outline.Add(new(2, 0, 0));
        west.Invalidate();
        Assert.Equal(2, Assert.Single(west.InRange(grid, a)));
        Assert.Equal(new[] { 1, 2 }, east.InRange(grid, b));
        Assert.Equal(1, Assert.Single(east.InRange(new FireGrid(2, 4, 2), b)));
    }
}
