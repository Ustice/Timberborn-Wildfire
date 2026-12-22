using Wildfire.Core;
using Candidate = Wildfire.Timberborn.Ash.TimberbornFertileAshCollectionCandidate;

namespace Wildfire.Timberborn.Tests;

public sealed class GathererRangeSurveyTests
{
    private static readonly FireGrid Grid = new(50, 50, 33);

    private static Candidate? Nearest(params Candidate[] cells) =>
        TimberbornGathererPostFertileAshCollectionAdapter.Nearest(Grid, (20, 20, 16), cells);

    [Fact]
    public void SurveyCountsOnlyTheLooseLayerAndKeepsTheLastSampleIfFlagLookupFails()
    {
        var soil = new TimberbornAshFieldEntry(7, WildfireAshQuality.Fertile, 3,
            TimberbornAshSourceKind.WorkedSoil, 0, 0, TimberbornAshFieldEntry.CurrentPersistenceVersion);
        var entries = new Dictionary<int, TimberbornAshFieldEntry> { [7] = soil };
        bool available = true;
        var survey = new GathererRangeSurvey(deposits =>
        {
            if (!available) throw new InvalidOperationException();
            Assert.Equal(new Candidate(7, 2), Assert.Single(deposits));
            return (3, 2);
        });
        survey.Sample(entries);
        Assert.Equal(new GathererRange(3, 1, 2, 0), survey.Last);

        available = false;
        entries[8] = soil with { CellIndex = 8, Quality = WildfireAshQuality.Tainted };
        Assert.Throws<InvalidOperationException>(() => survey.Sample(entries));
        Assert.Equal(new GathererRange(3, 1, 2, 0), survey.Last);
    }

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
