namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    [Theory]
    [InlineData(250, 2, false)]
    [InlineData(125, 4, true)]
    public void SlowFansShareTheCrossingOnStrokesThatMoveSmoke(int power, int interval, bool remote)
    {
        // Independent plumes downstream keep both rotors in phase even when
        // only one can move the smoke at the crossing.
        var step = new FireSimStepCoordinator(32, 16);
        FanDraft along = default, across = default;
        int left = 0, right = 0;
        for (int i = 0; i < 8 * interval; ++i)
        {
            if (i == interval + 1)
            {
                step = new FireSimStepCoordinator(32, 16);
                step.RestoreTick((uint)i);
                along = new(along.Remainder);
                across = new(across.Remainder);
            }
            if (remote) step.OfferFan(default, 1000, [Gas(20, 3), Gas(21)], _ => { });
            step.OfferFan(along, power, [Gas(1, 3), Gas(2), Gas(4, 3), Gas(5)], n => along = n);
            step.OfferFan(across, power, [Gas(1, 3), Gas(3), Gas(6, 3), Gas(7)], n => across = n);
            var backend = new RecordingBackend();
            step.Tick(backend);
            var edits = backend.AppliedChanges.Where(c => c.CellIndex < 10).ToArray();
            if ((i + 1) % interval != 0)
            {
                Assert.Empty(edits);
                continue;
            }
            Assert.Equal(6, edits.Length);
            Assert.Contains(Puff(1, 2), edits);
            Assert.Contains(Puff(5, 1), edits);
            Assert.Contains(Puff(7, 1), edits);
            if (edits.Contains(Puff(2, 1))) left++;
            if (edits.Contains(Puff(3, 1))) right++;
        }
        Assert.Equal((4, 4), (left, right));
    }

    [Fact]
    public void OffsetQuarterPowerFansChargeWhileTheOtherMovesTheSharedPlume()
    {
        var step = new FireSimStepCoordinator(12, 4);
        FanDraft along = new(500), across = default;
        for (int tick = 0; tick < 8; tick++)
        {
            step.OfferFan(along, 250, [Gas(1, 3), Gas(2)], n => along = n);
            step.OfferFan(across, 250, [Gas(1, 3), Gas(3)], n => across = n);
            var backend = new RecordingBackend();
            step.Tick(backend);
            Assert.Equal([Puff(1, 2), Puff(2 + tick % 2, 1)], backend.AppliedChanges);
        }
    }

    [Fact]
    public void ChargingAtACrossingStillRespectsPendingWorldEdits()
    {
        var step = new FireSimStepCoordinator(12, 4);
        step.OfferFan(new(500), 250, [Gas(1, 3), Gas(2)], _ => { });
        step.OfferFan(default, 250, [Gas(1, 3), Gas(3)], _ => Assert.Fail("Charged behind a blocked outlet"));
        step.RegisterChange(Puff(3, 7));
        var backend = new RecordingBackend();
        step.Tick(backend);
        Assert.Equal([Puff(1, 2), Puff(2, 1), Puff(3, 7)], backend.AppliedChanges);
    }

    [Fact]
    public void OtherStreetsCannotSteerACrossingOrChooseWhichTowerPays()
    {
        // Two crossing fans plus five independent streets. A settlement-wide
        // rotation would give the same outlet all six seven-step pulses.
        var step = new FireSimStepCoordinator(64, 32);
        step.RestoreTick(828);
        var backend = new RecordingBackend();
        for (int i = 0; i <= 35; i++)
        {
            var paid = new List<int>();
            if (i % 7 == 0)
            {
                for (int j = 0; j < 5; j++)
                {
                    int cell = 20 + 4 * j;
                    step.OfferFan(default, 1000, [Gas(cell, 3), Gas(cell + 1)], _ => { });
                    var remote = Plume();
                    remote[2] = remote[2] with { Lower = cell + 2, Upper = cell + 3 };
                    step.OfferMist(default, remote, _ => { });
                }
                step.OfferFan(default, 1000, [Gas(2, 3), Gas(3)], _ => { });
                step.OfferFan(default, 1000, [Gas(2, 3), Gas(4)], _ => { });
                step.OfferMist(default, Plume(), _ => paid.Add(3));
                step.OfferMist(default, Plume(), _ => paid.Add(4));
            }
            step.Tick(backend);
            if (i % 7 != 0) continue;
            int expected = 3 + i % 2;
            Assert.Equal([expected], paid);
            Assert.Contains(Puff(expected, 2), backend.AppliedChanges);
            Assert.Equal(24, backend.AppliedChanges.Length);
        }
    }

    [Fact]
    public void ALongDraftConnectsTwoCrossingsOnlyWhileItCanMoveSmoke()
    {
        var step = new FireSimStepCoordinator(32, 16);
        var backend = new RecordingBackend();
        for (int tick = 0; tick < 8; tick++)
        {
            step.OfferFan(default, 1000, [Gas(1, 3), Gas(2)], _ => { });
            step.OfferFan(default, 1000, [Gas(5, 3), Gas(6)], _ => { });
            // The long fan sweeps across both short fans. Turn it off
            // partway through its second rotation.
            if (tick < 4)
                step.OfferFan(default, 1000, [Gas(1, 3), Gas(3), Gas(5, 3), Gas(7)], _ => { });
            step.OfferFan(default, 1000, [Gas(10, 3), Gas(11)], _ => { });
            step.Tick(backend);
            Assert.Contains(Puff(11, 2), backend.AppliedChanges);
            // At tick 1 the second short fan wins, then the long fan
            // claims the first source. At tick 2 the long fan wins both.
            Assert.Contains(Puff(tick is 1 or 2 ? 3 : 2, 2), backend.AppliedChanges);
            Assert.Contains(Puff(tick == 2 ? 7 : 6, 2), backend.AppliedChanges);
        }
    }
}
