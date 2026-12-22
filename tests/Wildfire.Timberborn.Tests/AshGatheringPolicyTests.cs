using Wildfire.Core;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Tests;

public sealed class AshGatheringPolicyTests
{
    [Fact]
    public void DefaultCanTakeEitherGradeWithRoomButNeverSpentAsh()
    {
        var both = new AshCandidates(WildfireAshQuality.None, true, true);
        Assert.True(both.Accepts(WildfireAshQuality.Fertile));
        Assert.True(both.Accepts(WildfireAshQuality.Tainted));
        Assert.False(both.Accepts(WildfireAshQuality.Spent));
        Assert.False(both.Accepts(WildfireAshQuality.None));
        var one = both with { RoomForTainted = false };
        Assert.False(one.Accepts(WildfireAshQuality.Tainted));
        Assert.True(one.Any);
        Assert.False((one with { RoomForFertile = false }).Any);
    }

    [Fact]
    public void AnExplicitOrderNeverTakesTheOtherGradeEvenIfItWouldFit()
    {
        var clean = new AshCandidates(WildfireAshQuality.Fertile, false, true);
        var tainted = new AshCandidates(WildfireAshQuality.Tainted, true, false);
        Assert.False(clean.Any);
        Assert.False(tainted.Any);
        Assert.True((clean with { RoomForFertile = true }).Any);
        Assert.True((tainted with { RoomForTainted = true }).Any);
    }

    [Fact]
    public void BalancedOffersPlantsOneTurnAfterEachAutomaticTrip()
    {
        var policy = new AshGatheringPolicy();
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 0));
        policy.Started(GatheringPriority.Balanced);
        Assert.Equal(AshTurn.CheckPlantsFirst, policy.NextTurn(GatheringPriority.Balanced, 50));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 50));
    }

    [Fact]
    public void PlantsFirstNeverRepeatsThePlantSearchAndConsumesThePendingTurn()
    {
        var policy = new AshGatheringPolicy();
        policy.Started(GatheringPriority.Balanced);
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.PlantsFirst, 10));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 10));

        policy.Started(GatheringPriority.PlantsFirst);
        Assert.Equal(AshTurn.CheckPlantsFirst, policy.NextTurn(GatheringPriority.Balanced, 11));
    }

    [Fact]
    public void EmptySurveyDefersOnlyAutomaticSearchesInTheSameTimeline()
    {
        var policy = new AshGatheringPolicy();
        policy.NoTarget(50);
        Assert.Equal(AshTurn.Skip, policy.NextTurn(GatheringPriority.Balanced, 50));
        Assert.Equal(AshTurn.Skip, policy.NextTurn(GatheringPriority.PlantsFirst, 55));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.FertileAsh, 55));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.ContaminatedAsh, 55));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 56));
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 1));
    }

    [Fact]
    public void ExplicitTripClearsTheMissWithoutForcingAPlantTurn()
    {
        var policy = new AshGatheringPolicy();
        policy.NoTarget(50);
        policy.Started(GatheringPriority.FertileAsh);
        Assert.Equal(AshTurn.Search, policy.NextTurn(GatheringPriority.Balanced, 51));
    }
}
