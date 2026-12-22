using Wildfire.Core;
using Candidate = Wildfire.Timberborn.Ash.TimberbornFertileAshCollectionCandidate;

namespace Wildfire.Timberborn.Tests;

public sealed class GathererRangeSurveyTests
{
    private static readonly FireGrid Grid = new(50, 50, 33);

    private static Candidate? Nearest(params Candidate[] cells) =>
        TimberbornGathererPostFertileAshCollectionAdapter.Nearest(Grid, (20, 20, 16), cells);

    [Fact]
    public void RangeEstimateIncludesTheBoundaryAndCountsHeight()
    {
        var edge = new Candidate(Grid.ToIndex(20, 20, 32), 2);
        var outside = new Candidate(Grid.ToIndex(21, 20, 32), 3);
        Assert.Null(Nearest());
        Assert.Null(Nearest(outside));
        Assert.Equal(edge, Nearest(outside, edge));
    }

    [Fact]
    public void DistanceThenCellIndexWinEvenWhenStockOrEnumerationOrderDisagree()
    {
        var far = new Candidate(Grid.ToIndex(18, 20, 16), 2);
        var left = new Candidate(Grid.ToIndex(19, 20, 16), 1);
        var right = new Candidate(Grid.ToIndex(21, 20, 16), 3);
        Assert.Equal(left, Nearest(far, right, left));
        Assert.Equal(left, Nearest(left, right, far));
        Assert.Equal(left, Nearest(left, left with { Strength = 3 }));
    }
}
