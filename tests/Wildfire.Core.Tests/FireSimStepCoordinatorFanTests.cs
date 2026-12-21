namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    private static FanCell Gas(int index, byte smoke = 0, byte grade = 5) =>
        new(index, WildfireTransportFieldState.Empty with
        {
            Smoke = smoke,
            SmokeContamination = smoke == 0 ? (byte)0 : grade
        });

    private static FireSimChange Puff(int index, byte smoke, byte grade = 5) =>
        new(index, SetSmoke: smoke, SetSmokeContamination: smoke == 0 ? (byte)0 : grade);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GustMovesAtMostOneTileRegardlessOfOrientation(bool reverse)
    {
        var step = new FireSimStepCoordinator(12, 5);
        var backend = new RecordingBackend();
        int[] cells = reverse ? [10, 7, 4, 1] : [1, 4, 7, 10];
        var line = new[] { Gas(cells[0], 5), Gas(cells[1], 2), Gas(cells[2]), Gas(cells[3]) };
        step.OfferFan(default, 1000, line, _ => { });
        // A second fan cannot double-count the unchanged middle parcel.
        step.OfferFan(default, 1000, [line[1], Gas(0)], _ => { });
        step.Tick(backend);
        Assert.Equal([Puff(cells[0], 3), Puff(cells[2], 2)], backend.AppliedChanges);
    }

    [Fact]
    public void ASharedTransferLeavesBothSidesOfTheCrossingFree()
    {
        var step = new FireSimStepCoordinator(12, 6);
        var backend = new RecordingBackend();
        step.OfferFan(default, 1000, [Gas(3, 4), Gas(9)], _ => { });
        int credit = 500;
        step.OfferFan(new(credit), 250, [Gas(1, 1), Gas(2), Gas(3, 4), Gas(4, 1), Gas(5)],
            next => credit = next.Remainder);
        step.Tick(backend);

        Assert.Equal([Puff(3, 2), Puff(9, 2), Puff(1, 0), Puff(2, 1), Puff(4, 0), Puff(5, 1)],
            backend.AppliedChanges);
        Assert.Equal(0, credit);
    }

    [Fact]
    public void EmptyStretchOfAnActiveFanDoesNotBlockACrossingGust()
    {
        var step = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        step.OfferFan(default, 1000, [Gas(2), Gas(3), Gas(4, 4), Gas(5)], _ => { });
        step.OfferFan(default, 1000, [Gas(7, 4), Gas(2)], _ => { });
        step.Tick(backend);
        Assert.Equal([Puff(4, 2), Puff(5, 2), Puff(7, 2), Puff(2, 2)], backend.AppliedChanges);
    }

    [Fact]
    public void RejectedDraftDoesNotReserveTheCrossing()
    {
        var step = new FireSimStepCoordinator(12, 2);
        var backend = new RecordingBackend();
        step.OfferFan(default, 750, [Gas(1, 4), Gas(2), Gas(3, 4), Gas(4)], _ => Assert.Fail("Spent work"));
        step.OfferFan(default, 1000, [Gas(3, 4), Gas(9)], _ => { });
        step.Tick(backend);
        Assert.Equal([Puff(3, 2), Puff(9, 2)], backend.AppliedChanges);
    }

    [Fact]
    public void OutletBackpressurePreservesBothGradesAndSource()
    {
        var step = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        step.OfferFan(default, 1000, [Gas(2, 4, 0), Gas(3, 3), Gas(4, 6)], _ => { });
        step.Tick(backend);
        Assert.Equal([Puff(3, 2), Puff(4, 7)], backend.AppliedChanges);
    }

    [Fact]
    public void FractionalPowerSurvivesReloadAndStopsWithTheShaft()
    {
        var step = new FireSimStepCoordinator(12, 4);
        int credit = 0;
        foreach (int power in new[] { 250, 0, 250 })
        {
            var backend = new RecordingBackend();
            bool move = credit > 0 && power > 0;
            step.OfferFan(new(credit), power, [Gas(1, 1), Gas(3)], next => credit = next.Remainder);
            step.Tick(backend);
            if (move) Assert.Equal([Puff(1, 0), Puff(3, 1)], backend.AppliedChanges);
            else Assert.Empty(backend.AppliedChanges);
            Assert.Equal(move ? 0 : 500, credit);
        }
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(10, 2)]
    public void CompetingEditOrUploadLimitCannotSplitTransfer(int pending, int capacity)
    {
        var step = new FireSimStepCoordinator(12, capacity);
        var backend = new RecordingBackend();
        step.OfferFan(default, 750, [Gas(2, 3), Gas(3), Gas(4, 3), Gas(5)], _ => Assert.Fail("Spent work"));
        step.RegisterChange(Puff(pending, 2));
        step.Tick(backend);
        Assert.Equal([Puff(pending, 2)], backend.AppliedChanges);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void StalledOutletOrPendingEditPreservesThePartialStroke(int obstacle)
    {
        var step = new FireSimStepCoordinator(12, 5);
        var backend = new RecordingBackend();
        FanCell[] line = [Gas(0), Gas(1, 2), obstacle switch
        {
            0 => Gas(2, 7),
            1 => Gas(2, 1, 0),
            _ => Gas(2)
        }];
        step.OfferFan(new(500), 250, line, _ => Assert.Fail("Spent a stroke without a free destination"));
        if (obstacle == 2) step.RegisterChange(Puff(2, 3));
        step.Tick(backend);
        if (obstacle == 2) Assert.Equal([Puff(2, 3)], backend.AppliedChanges);
        else Assert.Empty(backend.AppliedChanges);
    }

    [Fact]
    public void OpposingFansCannotPushTheSameCloudTwice()
    {
        var step = new FireSimStepCoordinator(12, 6);
        var backend = new RecordingBackend();
        step.OfferFan(default, 1000, [Gas(1), Gas(2, 3), Gas(3)], _ => { });
        step.OfferFan(default, 750, [Gas(3), Gas(2, 3), Gas(1)], _ => Assert.Fail("Second fan won the same parcel"));
        step.Tick(backend);
        Assert.Equal([Puff(2, 1), Puff(3, 2)], backend.AppliedChanges);
    }

    [Fact]
    public void FractionalWorkDoesNotAdvanceOnFailedDispatch()
    {
        var step = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend { FailingStage = "swap" };
        bool advanced = false;
        step.OfferFan(default, 750, [Gas(1, 3), Gas(2)], _ => advanced = true);
        Assert.Throws<FireSimStepInputException>(() => step.Tick(backend));
        Assert.False(advanced);
    }
}
