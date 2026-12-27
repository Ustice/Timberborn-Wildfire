using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BrigadeSurveyTests
{
    [Fact]
    public void OnlyVolunteersWithAShoreAttemptCanTryTankBackup()
    {
        var survey = new BrigadeSurvey<int>(considerTanks: true);
        survey.OutsideRange();
        survey.ConsiderDetour(1, turn: 1);
        Assert.False(survey.OnlyDistant);
        Assert.Equal(BellStandby.NoApproach, survey.Standby);
        survey.ConsiderDetour(2, turn: 1);
        Assert.Null(survey.BackupCandidates);

        Assert.False(survey.RecordShore(3, ShoreOffer.NoStorage));
        Assert.False(survey.RecordShore(4, ShoreOffer.NoShore));
        Assert.Equal(2, survey.Detour);
        Assert.False(survey.RecordShore(survey.Detour!.Value, ShoreOffer.Blocked));
        Assert.Equal([3, 4, 2], survey.BackupCandidates);
        Assert.Equal(BellStandby.NoApproach, survey.Standby);
    }

    [Fact]
    public void OnlyAShoreOfferEndsTheWorkplaceSearch()
    {
        var survey = new BrigadeSurvey<int>(considerTanks: true);
        Assert.False(survey.RecordShore(1, ShoreOffer.NoShore));
        Assert.True(survey.RecordShore(2, ShoreOffer.Offered));
        Assert.False(survey.RecordShore(3, ShoreOffer.NoStorage));
        Assert.Equal([1, 3], survey.BackupCandidates);
        Assert.False(survey.OnlyDistant);
    }

    [Fact]
    public void ShoreOnlyKeepsTheLastRouteFailureThroughLessSpecificMisses()
    {
        var survey = new BrigadeSurvey<int>(considerTanks: false);
        Assert.Equal(BellStandby.NoVolunteer, survey.Standby);
        survey.OutsideRange();
        Assert.True(survey.OnlyDistant);
        survey.MissedApproach();
        Assert.False(survey.OnlyDistant);
        Assert.Equal(BellStandby.NoApproach, survey.Standby);
        survey.RecordShore(1, ShoreOffer.NoStorage);
        Assert.Equal(BellStandby.NoStorage, survey.Standby);
        survey.RecordShore(2, ShoreOffer.NoShore);
        survey.RecordShore(3, ShoreOffer.NoStorage);
        survey.MissedApproach();
        survey.OutsideRange();
        Assert.False(survey.OnlyDistant);
        Assert.Equal(BellStandby.NoShore, survey.Standby);
        Assert.Null(survey.BackupCandidates);
    }

    [Fact]
    public void ABlockedRouteStaysVisibleRegardlessOfWorkplaceOrder()
    {
        var failures = new[] { ShoreOffer.NoStorage, ShoreOffer.NoShore, ShoreOffer.Blocked };
        for (int start = 0; start < failures.Length; start++)
        {
            var survey = new BrigadeSurvey<int>(considerTanks: true);
            for (int i = 0; i < failures.Length; i++)
                Assert.False(survey.RecordShore(i, failures[(start + i) % failures.Length]));
            Assert.Equal(BellStandby.NoApproach, survey.Standby);
            Assert.Equal([0, 1, 2], survey.BackupCandidates);
            Assert.True(survey.RecordShore(3, ShoreOffer.Offered));
        }
    }

    [Fact]
    public void AShorterShiftRestartsTheDetourAtTheFirstBlockedWorker()
    {
        int turn = 0;
        int Survey(params int[] blocked)
        {
            var survey = new BrigadeSurvey<int>(considerTanks: false);
            foreach (var worker in blocked) survey.ConsiderDetour(worker, turn);
            turn = survey.NextTurn;
            return survey.Detour!.Value;
        }

        Assert.Equal(10, Survey(10, 20, 30));
        Assert.Equal(20, Survey(10, 20, 30));
        Assert.Equal(40, Survey(40, 50));
        Assert.Equal(50, Survey(40, 50));
        Assert.Equal(40, Survey(40, 50));
    }
}
