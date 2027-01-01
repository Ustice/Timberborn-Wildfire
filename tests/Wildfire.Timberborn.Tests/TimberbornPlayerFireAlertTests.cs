namespace Wildfire.Core.Tests;

public sealed class TimberbornPlayerFireAlertTests
{
    [Fact]
    public void ScoreNeedsConfirmedWorkshopFlameAndKeepsBuildingStartsAcrossTicks()
    {
        var sink = new TimberbornPlayerFireAlertSink(new RecordingPlayerNotificationSink(), new RecordingFireLogSink());
        sink.ConfigureGrid(new(64, 1, 1));
        sink.BeginAlertDispatch(1);
        sink.ExpectNaturalIgnition(1, 5, "Workshop", workshop: true);
        sink.PublishAlert(new(4, 1, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(1);
        Assert.Equal(default, sink.TakeScoreEvents());
        sink.BeginAlertDispatch(2);
        sink.ExpectNaturalIgnition(2, 5, "Workshop", workshop: true);
        sink.PublishAlert(new(5, 2, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(2);
        sink.BeginAlertDispatch(3);
        sink.PublishConsequences(new(3, []) { BuildingIgnitions = [7] });
        sink.CompleteAlertDispatch(3);
        Assert.Equal(new Wildfire.Timberborn.Audio.ScoreEvents(true, true), sink.TakeScoreEvents());
        Assert.Equal(default, sink.TakeScoreEvents());
    }

    [Fact]
    public void RestoredFireHasOneLocationWithoutAnIgnitionAndLetsABuildingInterrupt()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ConfigureGrid(new(64, 1, 1), (_, building) => building ? "Building" : "Grove", key => key);
        sink.AnnounceRestoredFire(37, -1);
        Assert.Empty(player.WarningMessages);
        sink.AnnounceRestoredFire(37, 3);
        Assert.Equal(TimberbornPlayerFireAlertCounters.Empty, sink.Counters);
        sink.BeginAlertDispatch(38);
        sink.PublishConsequences(new(38, [Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 1, 1, null)]));
        sink.CompleteAlertDispatch(38);
        sink.BeginAlertDispatch(42);
        sink.PublishAlert(new(4, 42, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(42);
        sink.BeginAlertDispatch(43);
        sink.PublishAlert(new(5, 43, TimberbornFireAlertKind.FireStarted, 8));
        sink.PublishConsequences(new(43, []) { BuildingIgnitions = [5] });
        sink.CompleteAlertDispatch(43);
        Assert.Equal(["Wildfire.FireAlert.Restored", "Building"], player.WarningMessages);
        Assert.Equal([3, 5], player.FocusCellIndices);
    }

    [Fact]
    public void FailedRestoredAlertDoesNotInterruptLoadOrSilenceTheNextFlame()
    {
        var sink = new TimberbornPlayerFireAlertSink(new ThrowingPlayerNotificationSink(), new RecordingFireLogSink());
        sink.ConfigureGrid(new(16, 1, 1), localize: key => key);
        sink.AnnounceRestoredFire(5, 3);
        sink.BeginAlertDispatch(6);
        sink.PublishAlert(new(4, 6, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(6);
        Assert.Equal(1, sink.Counters.PresentationFailureCount);
    }

    [Fact]
    public void OwnedBuildingIgnitionInterruptsAnOrdinaryWarningAndKeepsItsOwnCoverage()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ConfigureGrid(new(64, 1, 1), (cell, building) => $"{cell} building={building}");
        var consumer = new TimberbornFireDeltaConsumer(NullTimberbornFireLogSink.Instance, new(alertSink: sink));
        CellDelta Flame(int cell) => new(cell, 3, PackedCell.SetBurningLevel(3, 1));
        consumer.Consume(1, [Flame(1)]);
        sink.ExpectNaturalIgnition(2, 2, "Plant caught fire.");
        var batch = new TimberbornOwnedConsequenceBatchResult(0, 0,
            TimberbornBurnDamageApplySummary.Empty with { Tick = 2 }, TimberbornTreeBurnConsequenceSummary.Empty,
            TimberbornCropBurnConsequenceSummary.Empty, default, 0, default) { BuildingIgnitions = [44, 37] };
        consumer.ConsumeOwned(new(new([Flame(2), Flame(44), Flame(37)], 2), batch));
        Assert.Equal(["1 building=False", "37 building=True"], player.WarningMessages);
        Assert.Equal([1, 37], player.FocusCellIndices);
        Assert.Equal(2, sink.Counters.StructureOnFireEventCount);
        Assert.Equal(1, sink.Counters.StructureOnFireNotificationCount);
        Assert.Equal(2, sink.Counters.ActiveFireEventCount);
        consumer.Consume(50, [Flame(12)]);
        Assert.Equal("12 building=False", player.WarningMessages.Last());
    }

    [Theory]
    [InlineData(false, 37)]
    [InlineData(true, 12)]
    public void AStockLossTargetsThePaidCellUnlessANewIgnitionNeedsAttention(bool ignition, int target)
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ConfigureGrid(new(64, 1, 1), (_, _) => "Fire.", _ => "Goods burned.");
        var consumer = new TimberbornFireDeltaConsumer(NullTimberbornFireLogSink.Instance, new(alertSink: sink));
        var storage = new TimberbornOwnedStorageEffectSummary { DestroyedItems = 1, LossCell = 37 };
        var batch = new TimberbornOwnedConsequenceBatchResult(0, 0,
            TimberbornBurnDamageApplySummary.Empty with { Tick = 1 }, TimberbornTreeBurnConsequenceSummary.Empty,
            TimberbornCropBurnConsequenceSummary.Empty, storage, 0, default);
        // A remote cell exhausted its fuel before the partial inventory withdrawal.
        ushort flame = PackedCell.SetBurningLevel(3, 1);
        CellDelta unrelated = ignition ? new(12, 3, flame) : new(12, flame, 0);
        consumer.ConsumeOwned(new(new([unrelated, new(37, flame, PackedCell.SetFuel(flame, 2))], 1), batch));
        Assert.Equal([target], player.FocusCellIndices);
        Assert.Equal([ignition ? "Fire. Goods burned." : "Goods burned."], player.WarningMessages);
    }

    [Fact]
    public void FirstBuildingBreaksThroughThenNearbyBuildingsShareTheReminder()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ConfigureGrid(new(96, 1, 1), (_, building) => building ? "Building" : "Grove");
        void Ignite(uint tick, int cell, bool building)
        {
            sink.BeginAlertDispatch(tick);
            sink.PublishAlert(new(cell, tick, TimberbornFireAlertKind.FireStarted, 9));
            if (building) sink.PublishConsequences(new(tick, []) { BuildingIgnitions = [cell] });
            sink.CompleteAlertDispatch(tick);
        }

        Ignite(1, 3, false);
        Ignite(2, 4, true);
        Ignite(14, 5, true);
        Ignite(15, 6, false);
        Ignite(16, 80, true);
        Ignite(31, 7, true);
        Ignite(32, 8, true);
        Assert.Equal([3, 4, 80, 8], player.FocusCellIndices);
        Assert.Equal(["Grove", "Building", "Building", "Building"], player.WarningMessages);
    }

    [Theory]
    [InlineData(92107, 92747)]
    [InlineData(92747, 92107)]
    public void TiedWaterfallsFlamesKeepTheSameFocusRegardlessOfReadbackOrder(int first, int second)
    {
        var history = new FireWarningHistory();
        history.Reset(new FireGrid(128, 128, 33));
        void Choose(uint tick, int? origin)
        {
            history.Begin(tick);
            history.Consider(first, tick, first == origin);
            history.Consider(second, tick, second == origin);
        }

        Choose(45, null);
        Assert.Equal(92107, history.Target);
        Choose(45, 92747);
        Assert.Equal(92747, history.Target);
        history.Sent(45);
        Choose(46, null);
        Assert.Equal(92107, history.Target);
        Choose(46, 92747);
        history.Consider(92800, 46, false);
        Assert.Equal(92800, history.Target);
    }

    [Fact]
    public void LossReportKeepsTheWatchAndNamesOnlyConfirmedKindsOfDamage()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        var visited = new List<int>();
        sink.ConfigureGrid(new(64, 1, 1), (cell, _) =>
        {
            visited.Add(cell);
            return "Fire beyond response range.";
        }, key => key.Split('.').Last());

        void Notify(uint tick, bool spreading, params FireLoss[] losses)
        {
            sink.BeginAlertDispatch(tick);
            if (spreading) sink.PublishAlert(new(5, tick, TimberbornFireAlertKind.FireStarted, 8));
            sink.PublishConsequences(new(tick, losses.Select(loss =>
                Event(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, 2, 2, 3)
                    with { Loss = loss }).ToArray()));
            sink.CompleteAlertDispatch(tick);
        }

        Notify(1, true, FireLoss.Trees);
        Notify(2, true, FireLoss.Trees);
        Notify(50, false, FireLoss.Harvest);
        Notify(100, false, FireLoss.Goods);
        Notify(150, true, FireLoss.Harvest, FireLoss.Trees);
        Notify(200, false, FireLoss.Trees, FireLoss.Goods);
        Assert.Equal([5, 5], visited);
        Assert.Equal(["Fire beyond response range. TreeLoss", "HarvestLoss", "GoodsLoss",
            "Fire beyond response range. PlantLoss", "MixedLoss"], player.WarningMessages);
    }

    [Fact]
    public void OnlyDisplayedOrdinaryFiresCheckTheWatchAtTheFinalCameraTarget()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        var visited = new List<int>();
        sink.ConfigureGrid(new(64, 1, 1), (cell, _) =>
        {
            visited.Add(cell);
            return "Fire beyond response range.";
        });
        void Ignite(uint tick, params int[] cells)
        {
            sink.BeginAlertDispatch(tick);
            foreach (int cell in cells) sink.PublishAlert(new(cell, tick, TimberbornFireAlertKind.FireStarted, 8));
            sink.PublishConsequences(new(tick, [Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 1, 1, 11, "ash")]));
            sink.CompleteAlertDispatch(tick);
        }

        sink.ExpectNaturalIgnition(1, 2, "Bakery caught fire.");
        Ignite(1, 2);
        Ignite(5, 3);
        Ignite(8, 4, 40);
        Assert.Equal([40], visited);
        Assert.Equal([2, 40], player.FocusCellIndices);
        Assert.Equal(["Bakery caught fire.", "Fire beyond response range."], player.WarningMessages);
        sink.BeginAlertDispatch(9);
        sink.PublishAlert(new(42, 9, TimberbornFireAlertKind.FireStarted, 8));
        sink.PublishConsequences(new(9, [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 1, 1, 22, "Lodge is burning")]));
        sink.CompleteAlertDispatch(9);
        Assert.Equal([40], visited);
        Assert.Contains("Lodge", player.WarningMessages.Last());
    }

    [Fact]
    public void UnavailableStationEvidenceCannotHideARealFire()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ConfigureGrid(new(12, 1, 1), (_, _) => throw new InvalidOperationException());
        sink.BeginAlertDispatch(1);
        sink.PublishAlert(new(8, 1, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(1);
        Assert.Equal([8], player.FocusCellIndices);
        Assert.Equal(["Wildfire: fire has started."], player.WarningMessages);
    }

    [Fact]
    public void ConfirmedSparkExplainsOneFireAndKeepsTheCameraOnTheSource()
    {
        var player = new RecordingPlayerNotificationSink();
        var log = new RecordingFireLogSink();
        var sink = new TimberbornPlayerFireAlertSink(player, log);
        sink.ConfigureGrid(new(64, 1, 1));
        var dispatch = new TimberbornFireDeltaConsumer(log, new(alertSink: sink));
        ushort cold = PackedCell.Pack(5, 0, 2, 0, 1, 0);
        ushort flame = PackedCell.Pack(5, 2, 2, 0, 1, 1);
        sink.ExpectNaturalIgnition(480, 51, "Bakery started a fire.");
        dispatch.Consume(480, [new(50, cold, flame), new(51, cold, flame), new(52, cold, flame)]);
        dispatch.Consume(485, [new(53, cold, flame)]);
        Assert.Equal(["Bakery started a fire."], player.WarningMessages);
        Assert.Equal([51], player.FocusCellIndices);
        Assert.Equal(4, sink.Counters.ActiveFireEventCount);
        dispatch.Consume(486, [new(2, cold, flame)]);
        Assert.Equal("Wildfire: fire has started.", player.WarningMessages.Last());
        Assert.Equal(2, player.FocusCellIndices.Last());
    }

    [Fact]
    public void RejectedSparkCannotNameAnUnrelatedOrLaterFire()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ExpectNaturalIgnition(1, 7, "Pine caught fire.");
        sink.BeginAlertDispatch(1);
        sink.PublishAlert(new(7, 1, TimberbornFireAlertKind.FuelSpent, 0));
        sink.PublishAlert(new(19, 1, TimberbornFireAlertKind.FireStarted, 8));
        sink.CompleteAlertDispatch(1);
        sink.BeginAlertDispatch(10);
        sink.PublishAlert(new(7, 10, TimberbornFireAlertKind.FireStarted, 6));
        sink.CompleteAlertDispatch(10);
        Assert.Equal([19, 7], player.FocusCellIndices);
        Assert.All(player.WarningMessages, text => Assert.DoesNotContain("Pine", text));
    }

    [Fact]
    public void KnownOriginCannotDisplaceAnotherStructureInDanger()
    {
        var player = new RecordingPlayerNotificationSink();
        var sink = new TimberbornPlayerFireAlertSink(player, new RecordingFireLogSink());
        sink.ExpectNaturalIgnition(12, 1, "Pine caught fire.");
        sink.BeginAlertDispatch(12);
        sink.PublishAlert(new(1, 12, TimberbornFireAlertKind.FireStarted, 8));
        sink.PublishConsequences(new(12, [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 1, 1, 4, "Lodge is burning")]));
        sink.CompleteAlertDispatch(12);
        Assert.Equal([4], player.FocusCellIndices);
        Assert.Contains("Lodge", Assert.Single(player.WarningMessages));
    }

    [Fact]
    public void NearbySpreadStaysQuietWithoutMaskingAnotherGroveOrHigherDanger()
    {
        FireGrid grid = new(64, 16, 8);
        RecordingPlayerNotificationSink notifications = new();
        TimberbornPlayerFireAlertSink sink = new(notifications, new RecordingFireLogSink());
        sink.ConfigureGrid(grid);
        int pine = grid.ToIndex(2, 4, 1);
        int crown = grid.ToIndex(3, 4, 6);
        int remote = grid.ToIndex(63, 3, 1);
        void Ignite(uint tick, params int[] cells)
        {
            sink.BeginAlertDispatch(tick);
            foreach (int cell in cells) sink.PublishAlert(new(cell, tick, TimberbornFireAlertKind.FireStarted, 10));
            sink.CompleteAlertDispatch(tick);
        }

        Ignite(1, pine);
        Ignite(4, crown, remote);
        for (uint tick = 5; tick <= 30; tick++) Ignite(tick, pine, remote);
        Assert.Equal([pine, remote], notifications.FocusCellIndices);
        Assert.Equal(55, sink.Counters.ActiveFireEventCount);
        Ignite(31, crown);
        Assert.Equal(crown, notifications.FocusCellIndices.Last());
        Assert.Contains("fire is active", notifications.WarningMessages.Last());
        sink.BeginAlertDispatch(32);
        sink.PublishConsequences(new(32, [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 1, 1, 8)]));
        sink.CompleteAlertDispatch(32);
        sink.PublishSmokeWarning(33, grid, new(14, 0, 0, false, RespiratoryHazard.Smoke, 1), "Coughing");
        Assert.Equal([pine, remote, crown, 8], notifications.FocusCellIndices);
        sink.PublishSmokeWarning(33, grid, new(14, 0, 0, true, RespiratoryHazard.Smoke, 1), "Choking");
        Assert.Equal([pine, remote, crown, 8, 14], notifications.FocusCellIndices);
        sink.Clear();
        sink.ConfigureGrid(grid);
        Ignite(34, pine);
        Assert.Equal("Wildfire: fire has started.", notifications.WarningMessages.Last());
    }

    [Fact]
    public void WarningsCountFalloutButDoNotReciteEverySimulationEvent()
    {
        RecordingPlayerNotificationSink notifications = new();
        TimberbornPlayerFireAlertSink sink = new(notifications, new RecordingFireLogSink());
        for (uint tick = 1; tick <= 120; tick++)
        {
            sink.BeginAlertDispatch(tick);
            sink.PublishAlert(new(2, tick, TimberbornFireAlertKind.FireStarted, Heat: 15));
            sink.PublishAlert(new(3, tick, TimberbornFireAlertKind.FuelSpent, Heat: 0));
            sink.PublishConsequences(new(tick, [
                Event(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, 2, 2, 3),
                Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 3, 3, 3)]));
            sink.CompleteAlertDispatch(tick);
        }
        Assert.Equal(4, notifications.WarningMessages.Count);
        Assert.Equal(360, sink.Counters.AshAftermathEventCount);
        Assert.Equal(240, sink.Counters.PlantCropResourceLossEventCount);
        Assert.Equal(116, sink.Counters.NotificationSuppressedThrottleCount);
        Assert.All(notifications.WarningMessages, message => Assert.DoesNotContain("ash", message));
        Assert.All(notifications.FocusCellIndices, cell => Assert.Equal(2, cell));
    }

    [Fact]
    public void RoutineAshAndFuelStayQuietWhileEscalatingDangerBreaksThrough()
    {
        RecordingPlayerNotificationSink notifications = new();
        TimberbornPlayerFireAlertSink sink = new(notifications, new RecordingFireLogSink());
        for (uint tick = 1; tick <= 120; tick++)
        {
            sink.BeginAlertDispatch(tick);
            sink.PublishConsequences(new(tick, [Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 1, 1, 4)]));
            sink.PublishAlert(new(4, tick, TimberbornFireAlertKind.FuelSpent, Heat: 2));
            sink.CompleteAlertDispatch(tick);
        }
        Assert.Single(notifications.WarningMessages);
        Assert.Equal(120, sink.Counters.AshAftermathEventCount);
        Assert.Equal(119, sink.Counters.NotificationSuppressedThrottleCount);
        sink.BeginAlertDispatch(121);
        sink.PublishConsequences(new(121, [Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 1, 1, 4)]));
        sink.CompleteAlertDispatch(121);
        sink.BeginAlertDispatch(122);
        sink.PublishAlert(new(6, 122, TimberbornFireAlertKind.FireStarted, Heat: 10));
        sink.CompleteAlertDispatch(122);
        sink.BeginAlertDispatch(123);
        sink.PublishConsequences(new(123, [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 1, 1, 9)]));
        sink.CompleteAlertDispatch(123);
        Assert.Equal([4, 4, 6, 9], notifications.FocusCellIndices);
    }

    [Fact]
    public void PublishesOneWarningPerDispatchWithAggregatedAlertCounts()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(12);
        sink.PublishAlert(new TimberbornFireAlertEvent(3, 12, TimberbornFireAlertKind.FireStarted, Heat: 11));
        sink.PublishAlert(new TimberbornFireAlertEvent(4, 12, TimberbornFireAlertKind.FireStarted, Heat: 15));
        sink.PublishAlert(new TimberbornFireAlertEvent(5, 12, TimberbornFireAlertKind.FuelSpent, Heat: 9));
        sink.CompleteAlertDispatch(12);

        Assert.Equal(["Wildfire: fire has started."], notificationSink.WarningMessages);
        Assert.Equal([3], notificationSink.FocusCellIndices);
        Assert.Equal(12u, sink.Counters.LastAlertTick);
        Assert.Equal(2, sink.Counters.LastFireStartedCount);
        Assert.Equal(1, sink.Counters.LastFuelSpentCount);
        Assert.Equal(15, sink.Counters.LastMaxHeat);
        Assert.Equal(1, sink.Counters.TotalNotificationCount);
        Assert.Equal(3, sink.Counters.LastFocusCellIndex);
        Assert.Equal(0, sink.Counters.PresentationFailureCount);
        Assert.True(sink.Counters.LastNotificationSent);
        Assert.Equal(3, sink.Counters.TotalSourceEventCount);
        Assert.Equal(2, sink.Counters.TotalCoalescedEventCount);
        Assert.Equal(3, sink.Counters.ActiveFireEventCount);
        Assert.Equal(1, sink.Counters.ActiveFireNotificationCount);
        Assert.Contains("wildfire_timberborn_world_consequence_feedback_updated", logSink.InfoMessages.Single());
    }

    [Fact]
    public void ZeroAlertDispatchDoesNotPublishOrClearLastVisibleAlertEvidence()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(12);
        sink.PublishAlert(new TimberbornFireAlertEvent(3, 12, TimberbornFireAlertKind.FireStarted, Heat: 11));
        sink.CompleteAlertDispatch(12);
        sink.BeginAlertDispatch(13);
        sink.CompleteAlertDispatch(13);

        Assert.Single(notificationSink.WarningMessages);
        Assert.Equal([3], notificationSink.FocusCellIndices);
        Assert.Equal(12u, sink.Counters.LastAlertTick);
        Assert.Equal(1, sink.Counters.TotalNotificationCount);
        Assert.Equal("Wildfire: fire has started.", sink.Counters.LastMessage);
        Assert.Equal(3, sink.Counters.LastFocusCellIndex);
        Assert.Single(logSink.InfoMessages);
    }

    [Fact]
    public void PresentationFailuresAreRecordedWithoutThrowing()
    {
        ThrowingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(12);
        sink.PublishAlert(new TimberbornFireAlertEvent(3, 12, TimberbornFireAlertKind.FireStarted, Heat: 11));
        sink.CompleteAlertDispatch(12);

        Assert.Equal(0, sink.Counters.TotalNotificationCount);
        Assert.Equal(1, sink.Counters.PresentationFailureCount);
        Assert.Equal(1, sink.Counters.LogOnlyFallbackCount);
        Assert.False(sink.Counters.LastNotificationSent);
        Assert.Contains(
            logSink.WarningMessages,
            message => message.Contains("wildfire_timberborn_world_consequence_feedback_failed tick=12"));
    }

    [Fact]
    public void AggregatesWorldConsequenceClassesIntoOneNotification()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(21);
        sink.PublishAlert(new TimberbornFireAlertEvent(5, 21, TimberbornFireAlertKind.FireStarted, Heat: 9));
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            21,
            [
                Event(TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure, 3, 2, 6),
                Event(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, 8, 8, 7),
                Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 5, 5, 8),
            ]));
        sink.CompleteAlertDispatch(21);

        string message = Assert.Single(notificationSink.WarningMessages);
        Assert.Equal("Wildfire: buildings damaged; fire has started.", message);
        Assert.Equal([6], notificationSink.FocusCellIndices);
        Assert.Equal(17, sink.Counters.TotalSourceEventCount);
        Assert.Equal(16, sink.Counters.TotalCoalescedEventCount);
        Assert.Equal(1, sink.Counters.ActiveFireEventCount);
        Assert.Equal(3, sink.Counters.BuildingDamageClosureEventCount);
        Assert.Equal(8, sink.Counters.PlantCropResourceLossEventCount);
        Assert.Equal(5, sink.Counters.AshAftermathEventCount);
        Assert.Equal(1, sink.Counters.TotalNotificationCount);
        Assert.Equal(1, sink.Counters.BuildingDamageClosureNotificationCount);
        Assert.Equal(TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure, sink.Counters.LastPrimaryClass);
    }

    [Fact]
    public void StructureOnFireFeedbackUsesDistinctAlertClassAndCounters()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(24);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            24,
            [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 4, 2, 9, "2 structures on fire")]));
        sink.CompleteAlertDispatch(24);

        Assert.Equal(["Wildfire: 2 structures on fire."], notificationSink.WarningMessages);
        Assert.Equal([9], notificationSink.FocusCellIndices);
        Assert.Equal(4, sink.Counters.StructureOnFireEventCount);
        Assert.Equal(2, sink.Counters.StructureOnFireCoalescedEventCount);
        Assert.Equal(1, sink.Counters.StructureOnFireNotificationCount);
        Assert.Equal(0, sink.Counters.StructureOnFireNotificationSuppressedThrottleCount);
        Assert.Equal(0, sink.Counters.StructureOnFirePresentationFailureCount);
        Assert.Equal(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, sink.Counters.LastPrimaryClass);
    }

    [Fact]
    public void ThrottlesRepeatedConsequenceNotificationsWithoutDroppingCounters()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink, notificationThrottleTicks: 5);

        sink.BeginAlertDispatch(30);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            30,
            [Event(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, 3, 3, 4)]));
        sink.CompleteAlertDispatch(30);
        sink.BeginAlertDispatch(32);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            32,
            [Event(TimberbornWorldConsequenceFeedbackClass.AshAftermath, 2, 2, 5)]));
        sink.CompleteAlertDispatch(32);

        Assert.Single(notificationSink.WarningMessages);
        Assert.Equal(5, sink.Counters.TotalSourceEventCount);
        Assert.Equal(1, sink.Counters.TotalNotificationCount);
        Assert.Equal(1, sink.Counters.NotificationSuppressedThrottleCount);
        Assert.Equal(3, sink.Counters.PlantCropResourceLossEventCount);
        Assert.Equal(2, sink.Counters.AshAftermathEventCount);
        Assert.False(sink.Counters.LastNotificationSent);
        Assert.True(sink.Counters.LastNotificationSuppressed);
        Assert.Equal(TimberbornStepLog.Enabled, logSink.InfoMessages.Any(
            message => message.Contains("wildfire_timberborn_world_consequence_feedback_suppressed tick=32")));
    }

    [Fact]
    public void ThrottlesRepeatedStructureOnFireNotificationsWithoutDroppingCounters()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink, notificationThrottleTicks: 5);

        sink.BeginAlertDispatch(30);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            30,
            [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 3, 1, 4)]));
        sink.CompleteAlertDispatch(30);
        sink.BeginAlertDispatch(32);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            32,
            [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 5, 2, 7)]));
        sink.CompleteAlertDispatch(32);

        Assert.Single(notificationSink.WarningMessages);
        Assert.Equal(8, sink.Counters.StructureOnFireEventCount);
        Assert.Equal(3, sink.Counters.StructureOnFireCoalescedEventCount);
        Assert.Equal(1, sink.Counters.StructureOnFireNotificationCount);
        Assert.Equal(1, sink.Counters.StructureOnFireNotificationSuppressedThrottleCount);
        Assert.False(sink.Counters.LastNotificationSent);
        Assert.True(sink.Counters.LastNotificationSuppressed);
    }

    [Fact]
    public void StructureOnFirePresentationFailuresAreIsolated()
    {
        ThrowingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        sink.BeginAlertDispatch(35);
        sink.PublishConsequences(new TimberbornWorldConsequenceFeedbackInput(
            35,
            [Event(TimberbornWorldConsequenceFeedbackClass.StructureOnFire, 2, 1, 6)]));
        sink.CompleteAlertDispatch(35);

        Assert.Equal(0, sink.Counters.TotalNotificationCount);
        Assert.Equal(2, sink.Counters.StructureOnFireEventCount);
        Assert.Equal(1, sink.Counters.StructureOnFireCoalescedEventCount);
        Assert.Equal(1, sink.Counters.StructureOnFirePresentationFailureCount);
        Assert.Equal(1, sink.Counters.PresentationFailureCount);
        Assert.False(sink.Counters.LastNotificationSent);
    }

    [Fact]
    public void ChokingCanReplaceARecentCoughAndMovesFocusToTheNewExposure()
    {
        RecordingPlayerNotificationSink notificationSink = new();
        RecordingFireLogSink logSink = new();
        TimberbornPlayerFireAlertSink sink = new(notificationSink, logSink);

        FireGrid grid = new(12, 12, 3);
        sink.PublishSmokeWarning(40, grid, new(1, 4, 1, false, RespiratoryHazard.Smoke, 2), "Coughing");
        sink.PublishSmokeWarning(41, grid, new(2, 4, 1, false, RespiratoryHazard.Smoke, 1), "Another cough");
        sink.PublishSmokeWarning(42, grid, new(5, 2, 2, true, RespiratoryHazard.ContaminatedSmoke, 1), "Choking on contaminated smoke");

        Assert.Equal(["Coughing", "Choking on contaminated smoke"], notificationSink.WarningMessages);
        Assert.Equal([grid.ToIndex(1, 4, 1), grid.ToIndex(5, 2, 2)], notificationSink.FocusCellIndices);
        Assert.Equal(4, sink.Counters.BeaverDangerDeathEventCount);
        Assert.Equal(2, sink.Counters.BeaverDangerDeathNotificationCount);
        Assert.Equal(TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath, sink.Counters.LastPrimaryClass);
    }

    private static TimberbornWorldConsequenceFeedbackEvent Event(
        TimberbornWorldConsequenceFeedbackClass eventClass,
        int sourceEvents,
        int affectedCells,
        int? focusCellIndex,
        string? detail = null)
    {
        return new TimberbornWorldConsequenceFeedbackEvent(
            eventClass,
            Tick: 0,
            SourceEventCount: sourceEvents,
            AffectedCellCount: affectedCells,
            FocusCellIndex: focusCellIndex,
            Detail: detail ?? eventClass.ToString());
    }

    private sealed class RecordingPlayerNotificationSink : ITimberbornPlayerNotificationSink
    {
        public List<string> WarningMessages { get; } = [];

        public List<int?> FocusCellIndices { get; } = [];

        public void SendWarning(TimberbornPlayerFireNotification notification)
        {
            WarningMessages.Add(notification.Message);
            FocusCellIndices.Add(notification.FocusCellIndex);
        }
    }

    private sealed class ThrowingPlayerNotificationSink : ITimberbornPlayerNotificationSink
    {
        public void SendWarning(TimberbornPlayerFireNotification notification)
        {
            throw new InvalidOperationException("notification boom");
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public List<string> WarningMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
            WarningMessages.Add(message);
        }
    }

}
