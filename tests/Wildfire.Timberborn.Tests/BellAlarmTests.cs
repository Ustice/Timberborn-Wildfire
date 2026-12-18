using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Tests;

public sealed class BellAlarmTests
{
    [Fact]
    public void FireInRangeCallsEvenBeforeAPathWaterOrLaborIsAvailable()
    {
        var calling = Enum.GetValues<BellStandby>().Where(BellAlarm.Calling);
        Assert.Equal([BellStandby.NoParticipation, BellStandby.NoCrew, BellStandby.NoVolunteer, BellStandby.OutOfRange,
            BellStandby.NoApproach, BellStandby.NoStorage, BellStandby.NoShore, BellStandby.NoBackup, BellStandby.Rechecking], calling);
    }

    [Fact]
    public void SwingIsBoundedAndThePullHangsNearlyVertical()
    {
        var alarm = new BellAlarm();
        var angles = new List<float>();
        for (int frame = 0; frame < 120; frame++)
        {
            alarm.Advance(true, 1f / 60, 1);
            angles.Add(alarm.Yoke);
            Assert.InRange(alarm.Striker, -38, 38);
            Assert.InRange(alarm.Yoke + alarm.Pull, -7.001f, 7.001f);
        }
        Assert.InRange(angles.Max(), 28, 29);
        Assert.InRange(angles.Min(), -29, -28);
    }

    [Fact]
    public void PauseFreezesTheWholeAssemblyAndAllClearLetsItSettle()
    {
        var alarm = new BellAlarm();
        alarm.Advance(true, .4f, 1);
        var pose = (alarm.Yoke, alarm.Striker, alarm.Pull);
        Assert.True(alarm.Moving);
        alarm.Advance(false, 1, 0);
        Assert.Equal(pose, (alarm.Yoke, alarm.Striker, alarm.Pull));
        alarm.Advance(false, .1f, 1);
        Assert.True(alarm.Moving);
        alarm.Advance(false, .7f, 1);
        Assert.False(alarm.Moving);
        Assert.Equal((0f, 0f, 0f), (alarm.Yoke, alarm.Striker, alarm.Pull));
    }
}
