namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    [Theory]
    [InlineData(250, 250, 20, 20)]
    [InlineData(125, 125, 10, 10)]
    [InlineData(250, 125, 30, 10)]
    [InlineData(125, 250, 10, 30)]
    [InlineData(375, 375, 30, 30)]
    [InlineData(750, 750, 60, 60)]
    [InlineData(189, 189, 15, 15)]
    [InlineData(249, 249, 20, 19)]
    [InlineData(252, 252, 20, 20)]
    [InlineData(752, 752, 60, 60)]
    public void CrossingFansShareCoincidentStrokesAcrossShaftCycles(
        int alongPower, int acrossPower, int expectedAlong, int expectedAcross)
    {
        // Independent plumes downstream keep both rotors moving even when
        // only one can move the smoke at the crossing. A distant fan should
        // have no say in which of the two streets gets the shared plume.
        var step = new FireSimStepCoordinator(32, 16);
        step.RestoreTick(3);
        FanDraft along = default, across = default;
        int left = 0, right = 0;
        for (int i = 0; i < 80; i++)
        {
            if (i > 0 && i % 11 == 0)
            {
                step = new FireSimStepCoordinator(32, 16);
                step.RestoreTick((uint)i + 3);
                along = new(along.Remainder);
                across = new(across.Remainder);
            }
            if (i % 2 == 0) step.OfferFan(default, 1000, [Gas(20, 3), Gas(21)], _ => { });
            step.OfferFan(along, alongPower, [Gas(1, 3), Gas(2), Gas(4, 3), Gas(5)], n => along = n);
            step.OfferFan(across, acrossPower, [Gas(1, 3), Gas(3), Gas(6, 3), Gas(7)], n => across = n);
            var backend = new RecordingBackend();
            step.Tick(backend);
            var edits = backend.AppliedChanges.Where(c => c.CellIndex < 10).ToArray();

            // One band per step at half power. Check each downstream
            // plume and the one winning transfer at the intersection.
            const int halfPower = FanDraft.FullPower / 2;
            int Stroke(int power) => (i + 1) * power / halfPower - i * power / halfPower;
            int a = Stroke(alongPower), b = Stroke(acrossPower);
            if (a + b == 0)
            {
                Assert.Empty(edits);
                continue;
            }
            Assert.Equal(2 + (a > 0 ? 2 : 0) + (b > 0 ? 2 : 0), edits.Length);
            if (a > 0) Assert.Contains(Puff(5, (byte)a), edits);
            if (b > 0) Assert.Contains(Puff(7, (byte)b), edits);
            var winner = Assert.Single(edits, c => c.CellIndex is 2 or 3);
            int moved = winner.CellIndex == 2 ? a : b;
            Assert.True(moved > 0);
            Assert.Contains(Puff(1, (byte)(3 - moved)), edits);
            Assert.Equal(Puff(winner.CellIndex, (byte)moved), winner);
            if (winner.CellIndex == 2) left += moved;
            else right += moved;
        }
        Assert.Equal((expectedAlong, expectedAcross), (left, right));
    }

    [Fact]
    public void SlowMotorCanChargeWhileAFasterFanMovesSmoke()
    {
        var step = new FireSimStepCoordinator(12, 4);
        FanDraft slower = default;
        step.OfferFan(default, 1000, [Gas(1, 3), Gas(2)], _ => { });
        step.OfferFan(slower, 150, [Gas(1, 3), Gas(3)], n => slower = n);
        var backend = new RecordingBackend();
        step.Tick(backend);
        Assert.Equal([Puff(1, 1), Puff(2, 2)], backend.AppliedChanges);
        Assert.Equal(300, slower.Remainder);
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
