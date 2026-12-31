namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    [Fact]
    public void AShortenedDraftCannotPushSmokeThroughTheOldOutlet()
    {
        var step = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        FanCell[] line = [Gas(1, 3), Gas(2), Gas(3, 2), Gas(4)];
        foreach (int reach in new[] { 4, 2, 4 })
        {
            step.OfferFan(default, 1000, line.AsSpan(0, reach), _ => { });
            step.Tick(backend);
            FireSimChange[] expected = [Puff(1, 1), Puff(2, 2), Puff(3, 0), Puff(4, 2)];
            Assert.Equal(expected[..reach], backend.AppliedChanges);
        }
    }

    [Fact]
    public void SamplingASecondTowerDoesNotReplaceTheFirstStrip()
    {
        var step = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        int paid = 0;
        var strip = Plume();
        step.OfferMist(default, strip, _ => paid++);
        strip[2] = strip[2] with { Lower = 2, Upper = 6 };
        step.OfferMist(default, strip, _ => paid++);
        Array.Clear(strip);
        step.Tick(backend);

        Assert.Equal(2, paid);
        Assert.Equal([1, 5, 2, 6], backend.AppliedChanges.Select(c => c.CellIndex));
    }

    [Fact]
    public void DeviceReceiptsFollowTheInputAndSurviveClearingTheNextOffers()
    {
        var step = new FireSimStepCoordinator(16, 5);
        var backend = new RecordingBackend();
        var order = new List<string>();
        var input = new FireSimChange(13, AddHeat: 1);
        step.OfferFan(default, 750, [Gas(8, 3), Gas(9)], next =>
        {
            Assert.Equal(500, next.Remainder);
            order.Add("fan");
        });
        step.OfferMist(default, Plume(), next =>
        {
            Assert.True(next.Active);
            order.Add("mist");
        });
        using var subscription = step.Subscribe(new Listener(_ => order.Add("listener")));
        Assert.NotNull(step.TryTickWithInput(backend, input, () =>
        {
            Assert.Equal("swap:1", backend.Events.Last());
            step.ClearAirOffers();
            order.Add("input");
        }));
        Assert.Equal([1, 5, 8, 9, 13], backend.AppliedChanges.Select(c => c.CellIndex));
        Assert.Equal(["input", "mist", "fan", "listener"], order);
    }

    [Fact]
    public void ARefusedFanKeepsItsFractionUntilTheMistClearsTheCrossing()
    {
        var step = new FireSimStepCoordinator(16, 4);
        var backend = new RecordingBackend();
        FanDraft motor = new(112);
        var mist = default(MistCurtain);
        void OfferFan() => step.OfferFan(motor, 573, [Gas(5, 6), Gas(6)], next => motor = next);
        OfferFan();
        step.OfferMist(mist, Plume(), next => mist = next);
        step.Tick(backend);
        Assert.Equal([1, 5], backend.AppliedChanges.Select(c => c.CellIndex));
        Assert.Equal(112, motor.Remainder);

        // A paid cloud still ages without a new spray or deposit.
        step.OfferMist(mist, new MistColumn[MistCurtain.Width], next => mist = next);
        OfferFan();
        step.Tick(backend);
        Assert.Equal([Puff(5, 5), Puff(6, 1)], backend.AppliedChanges);
        Assert.Equal(258, motor.Remainder);
        Assert.True(mist.Active);
    }

    [Fact]
    public void RejectedStripDiscardsStagedWaterAndPendingDraftsBeforeRetry()
    {
        var step = new FireSimStepCoordinator(16, 6);
        var backend = new RecordingBackend();
        var invalid = Plume();
        invalid[0] = invalid[2] with { Lower = 7, Upper = 8 };
        invalid[1] = invalid[0];
        step.OfferMist(default, Plume(hot: true), _ => Assert.Fail("Paid for an abandoned spray"));
        step.OfferMist(default, invalid, _ => Assert.Fail("Paid for overlapping columns"));
        step.OfferFan(default, 250, [Gas(10, 3), Gas(11)], _ => Assert.Fail("Replayed an old draft"));
        Assert.Throws<ArgumentException>(() => step.Tick(backend));
        Assert.Empty(backend.Events);

        step.OfferFan(default, 1000, [Gas(5, 3), Gas(6)], _ => { });
        step.Tick(backend);
        Assert.Equal([Puff(5, 1), Puff(6, 2)], backend.AppliedChanges);
    }

    [Fact]
    public void FailedPaymentAfterSwapStopsLaterReceiptsAndCannotBeRetried()
    {
        var step = new FireSimStepCoordinator(16, 4);
        var backend = new RecordingBackend();
        int attempts = 0;
        step.OfferMist(default, Plume(), _ =>
        {
            attempts++;
            throw new InvalidOperationException("Stock changed");
        });
        step.OfferFan(default, 250, [Gas(10, 3), Gas(11)], _ => Assert.Fail("Advanced a later motor"));
        var failure = Assert.Throws<FireSimStepInputException>(() => step.Tick(backend));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.Equal("Stock changed", failure.InnerException!.Message);
        Assert.Equal("swap:1", backend.Events.Last());
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
        Assert.Equal(1, attempts);
    }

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

    [Theory]
    [InlineData(250, 150)]
    [InlineData(150, 250)]
    [InlineData(100, 125)]
    [InlineData(125, 100)]
    public void SinglePlumeDoesNotGiveEveryContestedStrokeToOneStreet(int alongPower, int acrossPower)
    {
        // No other smoke to move. A motor that loses the crossing keeps
        // its fraction, shifting its next stroke relative to the other shaft.
        var step = new FireSimStepCoordinator(12, 4);
        FanDraft along = default, across = default;
        int left = 0, right = 0;
        for (int i = 0; i < 400; ++i)
        {
            if (i > 0 && i % 11 == 0)
            {
                step = new FireSimStepCoordinator(12, 4);
                step.RestoreTick((uint)i);
                along = new(along.Remainder);
                across = new(across.Remainder);
            }
            int alongBefore = along.Remainder;
            int acrossBefore = across.Remainder;
            int a = alongBefore + 2 * alongPower;
            int b = acrossBefore + 2 * acrossPower;
            step.OfferFan(along, alongPower, [Gas(1, 3), Gas(2)], n => along = n);
            step.OfferFan(across, acrossPower, [Gas(1, 3), Gas(3)], n => across = n);
            var backend = new RecordingBackend();
            step.Tick(backend);
            if (Math.Max(a, b) < FanDraft.FullPower)
            {
                Assert.Empty(backend.AppliedChanges);
                continue;
            }

            var winner = Assert.Single(backend.AppliedChanges, change => change.CellIndex != 1);
            Assert.InRange(winner.CellIndex, 2, 3);
            Assert.Equal([Puff(1, 2), Puff(winner.CellIndex, 1)], backend.AppliedChanges);
            bool alongWon = winner.CellIndex == 2;
            Assert.True((alongWon ? a : b) >= FanDraft.FullPower);
            if (Math.Min(a, b) < FanDraft.FullPower) continue;
            Assert.Equal(alongWon ? a - FanDraft.FullPower : alongBefore, along.Remainder);
            Assert.Equal(alongWon ? acrossBefore : b - FanDraft.FullPower, across.Remainder);

            // A single win on startup can hide a permanent bias later.
            if (i < 200) continue;
            if (alongWon) left++;
            else right++;
        }
        Assert.True(left > 0 && right > 0, $"Shared strokes won by each street were {left} and {right}.");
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
