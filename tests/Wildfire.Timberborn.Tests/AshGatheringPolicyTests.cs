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
    public void NoPlantTargetsMeansAnotherAshSearchWithoutAnIdleTurn()
    {
        var policy = new AshGatheringPolicy();
        policy.Started(true);
        Assert.True(policy.ShouldSearch(true, 10, false));
        policy.NoTarget(10);
        Assert.False(policy.ShouldSearch(true, 11, false));
    }

    [Fact]
    public void AutomaticAshGivesPlantsATurnAndSkipsRepeatedEmptySurveys()
    {
        var policy = new AshGatheringPolicy();
        Assert.True(policy.ShouldSearch(true, 0, true));
        policy.Started(true);
        Assert.False(policy.ShouldSearch(true, 50, true));
        Assert.True(policy.ShouldSearch(true, 50, true));
        policy.NoTarget(50);
        Assert.False(policy.ShouldSearch(true, 50, true));
        Assert.True(policy.ShouldSearch(false, 50, true));
        Assert.True(policy.ShouldSearch(true, 56, true));
        policy.Started(true);
        Assert.True(policy.ShouldSearch(false, 56, true));
        policy.Started(false);
        Assert.True(policy.ShouldSearch(false, 56, true));
    }
}
