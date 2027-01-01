using Wildfire.Core;
using Wildfire.Timberborn.Beavers;

namespace Wildfire.Timberborn.Alerts;

public sealed class TimberbornPlayerFireAlertSink : ITimberbornWorldConsequenceFeedbackSink
{
    private const uint DefaultNotificationThrottleTicks = 3;
    private readonly ITimberbornPlayerNotificationSink _notificationSink;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly uint _notificationThrottleTicks;
    private readonly List<TimberbornWorldConsequenceFeedbackEvent> _currentEvents = new();
    private int _currentFireStartedCount;
    private int _currentBuildingStarts;
    private int _currentFuelSpentCount;
    private int _currentMaxHeat;
    private readonly FireWarningHistory _fires = new();
    private Spark? _spark;
    private Func<int, bool, string>? _watchWarning;
    private Func<string, string>? _localize;
    private sealed record Spark(uint Tick, int Cell, string Message, bool Workshop);
    private Audio.ScoreEvents _scoreEvents;

    // Several simulation ticks can complete between audio frames.
    internal Audio.ScoreEvents TakeScoreEvents()
    {
        var pending = _scoreEvents;
        _scoreEvents = default;
        return pending;
    }
    private uint? _lastNotificationTick;
    private int _lastNotificationPriority;
    private const uint RoutineUpdateInterval = 120;
    private const uint UrgentUpdateInterval = 12;

    public TimberbornPlayerFireAlertSink(
        ITimberbornPlayerNotificationSink notificationSink,
        ITimberbornFireLogSink logSink,
        uint notificationThrottleTicks = DefaultNotificationThrottleTicks)
    {
        _notificationSink = notificationSink ?? throw new ArgumentNullException(nameof(notificationSink));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        if (notificationThrottleTicks == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(notificationThrottleTicks),
                notificationThrottleTicks,
                "The consequence feedback throttle must be positive.");
        }

        _notificationThrottleTicks = notificationThrottleTicks;
        Counters = TimberbornPlayerFireAlertCounters.Empty;
    }

    public TimberbornPlayerFireAlertCounters Counters { get; private set; }

    // Later feedback in the same step can be throttled. Counters only
    // describes that last dispatch, not the warning already on screen.
    internal bool SentWarningAt(uint tick) => _lastNotificationTick == tick;

    internal void SendLocationWarning(int cell, string message) =>
        _notificationSink.SendWarning(new TimberbornPlayerFireNotification(message, cell));

    internal void ExpectNaturalIgnition(uint tick, int cell, string message, bool workshop = false) =>
        _spark = new(tick, cell, message, workshop);

    internal void ConfigureGrid(FireGrid grid, Func<int, bool, string>? watchWarning = null,
        Func<string, string>? localize = null)
    {
        _scoreEvents = default;
        _watchWarning = watchWarning;
        _localize = localize;
        _spark = null;
        _fires.Reset(grid);
    }

    // A restored flame has no ignition delta. Keep it out of the simulation
    // counters but give the player the same quiet interval for nearby spread.
    internal void AnnounceRestoredFire(uint tick, int cell)
    {
        if (cell < 0 || _localize is null) return;
        try
        {
            SendLocationWarning(cell, _localize("Wildfire.FireAlert.Restored"));
            _fires.Begin(tick);
            _fires.Consider(cell, tick, false);
            _fires.Sent(tick);
            _lastNotificationTick = tick;
            _lastNotificationPriority = Priority(TimberbornWorldConsequenceFeedbackClass.ActiveFire);
            _logSink.Info($"wildfire_restored_fire_alert tick={tick} cell={cell}");
        }
        catch (Exception error)
        {
            _logSink.Warning($"wildfire_restored_fire_alert_failed tick={tick} error={error.GetType().Name}");
        }
    }

    public void BeginAlertDispatch(uint tick)
    {
        _currentFireStartedCount = 0;
        _currentBuildingStarts = 0;
        _currentFuelSpentCount = 0;
        _currentMaxHeat = 0;
        _fires.Begin(tick);
        _currentEvents.Clear();
    }

    public void PublishAlert(TimberbornFireAlertEvent alertEvent)
    {
        if (alertEvent.Kind == TimberbornFireAlertKind.FireStarted)
        {
            _currentFireStartedCount++;
            if (_spark is { Workshop: true } spark && spark.Tick == alertEvent.Tick && spark.Cell == alertEvent.CellIndex)
                _scoreEvents = _scoreEvents with { Workshop = true };
            if (_currentBuildingStarts == 0) ConsiderFire(alertEvent.CellIndex, alertEvent.Tick);
        }

        if (alertEvent.Kind == TimberbornFireAlertKind.FuelSpent)
        {
            _currentFuelSpentCount++;
        }

        _currentMaxHeat = Math.Max(_currentMaxHeat, alertEvent.Heat);
    }

    private void ConsiderFire(int cell, uint tick) =>
        _fires.Consider(cell, tick, _spark is { } spark && spark.Tick == tick && spark.Cell == cell);

    public void PublishConsequences(TimberbornWorldConsequenceFeedbackInput input)
    {
        if (input is null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (input.BuildingIgnitions is { Count: > 0 } cells)
        {
            // Prefer buildings over ordinary spread. Keep the same location
            // history, source priority and stable tie-break among buildings.
            if (_currentBuildingStarts == 0) _fires.Begin(input.Tick, building: true);
            _scoreEvents = _scoreEvents with { Building = true };
            _currentBuildingStarts += cells.Count;
            foreach (int cell in cells) ConsiderFire(cell, input.Tick);
        }
        _currentEvents.AddRange(input.Events.Where(static feedbackEvent => feedbackEvent.SourceEventCount > 0));
    }

    internal void PublishSmokeWarning(uint tick, FireGrid grid, SmokeWarning warning, string message)
    {
        if (warning.Count == 0) return;
        BeginAlertDispatch(tick);
        int cell = grid.ToIndex(warning.X, warning.Y, warning.Z);
        _currentEvents.Add(new(TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath,
            tick, warning.Count, 1, cell, message));
        Complete(tick, coughing: !warning.Choking);
    }

    public void CompleteAlertDispatch(uint tick) => Complete(tick, false);

    private void Complete(uint tick, bool coughing)
    {
        var spark = _spark;
        _spark = null;
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events = BuildCurrentEvents(tick);
        int sourceEventCount = events.Sum(static feedbackEvent => feedbackEvent.SourceEventCount);
        if (sourceEventCount == 0)
        {
            return;
        }

        TimberbornWorldConsequenceFeedbackClass primaryClass = SelectPrimaryClass(events);
        int? focus = SelectFocusCell(events);
        // Only a FireStarted delta can set Target. A queued spark can fail, or
        // a more important warning may need the camera somewhere else.
        string? sparkMessage = spark != null && spark.Tick == tick && spark.Cell == _fires.Target && focus == spark.Cell &&
            primaryClass is TimberbornWorldConsequenceFeedbackClass.ActiveFire or TimberbornWorldConsequenceFeedbackClass.StructureOnFire
            ? spark.Message : null;
        // A cell losing fuel is routine progress. Only new combustion warrants an alarm.
        int urgency = events.Max(e => e.EventClass == TimberbornWorldConsequenceFeedbackClass.ActiveFire &&
            _currentFireStartedCount == 0 ? Priority(TimberbornWorldConsequenceFeedbackClass.AshAftermath) : Priority(e.EventClass));
        // An ordinary cough must leave fresh fire warnings visible.
        // Choking retains the full priority of a beaver in danger.
        if (coughing) urgency = Priority(TimberbornWorldConsequenceFeedbackClass.ActiveFire) - 1;
        bool suppressedByThrottle = ShouldSuppressByThrottle(tick, urgency);
        string message = sparkMessage ?? (suppressedByThrottle ? null : WatchMessage(focus)) ?? FormatMessage(events);
        bool notificationSent = false;
        bool presentationFailed = false;
        int failureCount = Counters.PresentationFailureCount;
        int logOnlyFallbackCount = Counters.LogOnlyFallbackCount;

        if (suppressedByThrottle)
        {
            _logSink.StepInfo(
                "wildfire_timberborn_world_consequence_feedback_suppressed " +
                $"tick={tick} " +
                $"source_events={sourceEventCount} " +
                $"classes={FormatClasses(events)} " +
                $"message=\"{EscapeLogValue(message)}\"");
        }
        else
        {
            try
            {
                _notificationSink.SendWarning(new TimberbornPlayerFireNotification(message, focus));
                notificationSent = true;
                if (focus == _fires.Target) _fires.Sent(tick);
                _lastNotificationTick = tick;
                _lastNotificationPriority = urgency;
            }
            catch (Exception exception)
            {
                presentationFailed = true;
                failureCount++;
                logOnlyFallbackCount++;
                _logSink.Warning(
                    "wildfire_timberborn_world_consequence_feedback_failed " +
                    $"tick={tick} " +
                    $"message=\"{EscapeLogValue(exception.Message)}\" " +
                    $"fallback=\"{EscapeLogValue(message)}\"");
            }
        }

        Counters = Counters.AddDispatch(
            LastAlertTick: tick,
            LastFireStartedCount: _currentFireStartedCount,
            LastFuelSpentCount: _currentFuelSpentCount,
            LastMaxHeat: _currentMaxHeat,
            LastFocusCellIndex: focus,
            PresentationFailureCount: failureCount,
            LogOnlyFallbackCount: logOnlyFallbackCount,
            LastNotificationSent: notificationSent,
            LastNotificationSuppressed: suppressedByThrottle,
            LastPresentationFailed: presentationFailed,
            LastPrimaryClass: primaryClass,
            LastMessage: message,
            Events: events);
        if (suppressedByThrottle && !TimberbornStepLog.Enabled) return;
        _logSink.Info(
            "wildfire_timberborn_player_fire_alert_updated " +
            "wildfire_timberborn_world_consequence_feedback_updated " +
            $"tick={tick} " +
            $"fire_started={_currentFireStartedCount} " +
            $"fuel_spent={_currentFuelSpentCount} " +
            $"max_heat={_currentMaxHeat} " +
            $"focus_cell_index={FormatNullableNumber(Counters.LastFocusCellIndex)} " +
            $"source_events={sourceEventCount} " +
            $"coalesced_events={Counters.TotalCoalescedEventCount} " +
            $"classes={FormatClasses(events)} " +
            $"notification_sent={notificationSent.ToString().ToLowerInvariant()} " +
            $"notification_suppressed={suppressedByThrottle.ToString().ToLowerInvariant()} " +
            $"total_notifications={Counters.TotalNotificationCount} " +
            $"presentation_failures={Counters.PresentationFailureCount} " +
            $"log_only_fallbacks={Counters.LogOnlyFallbackCount} " +
            $"message=\"{EscapeLogValue(message)}\"");
    }

    // One incident can spread and damage several kinds of fuel in the same
    // step. Keep the camera on the new flame and describe losses separately.
    private string? WatchMessage(int? focus)
    {
        FireLoss losses = FireLoss.None;
        foreach (var e in _currentEvents)
        {
            if (e.EventClass == TimberbornWorldConsequenceFeedbackClass.AshAftermath) continue;
            if (_currentBuildingStarts > 0 && e.EventClass == TimberbornWorldConsequenceFeedbackClass.StructureOnFire &&
                e.FocusCellIndex == focus) continue;
            if (e.EventClass != TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss ||
                e.Loss == FireLoss.None || _localize == null) return null;
            losses |= e.Loss;
        }
        try
        {
            string? loss = losses == FireLoss.None ? null : _localize?.Invoke(LossKey(losses));
            if (_currentFireStartedCount == 0) return loss;
            if (_watchWarning is null || focus is not { } cell || _fires.Target != cell) return null;
            string watch = _watchWarning(cell, _currentBuildingStarts > 0);
            return loss is null ? watch : watch + " " + loss;
        }
        catch (Exception error)
        {
            _logSink.Warning($"wildfire_watch_warning_unavailable cell={focus} error={error.GetType().Name}");
            return null;
        }
    }

    private static string LossKey(FireLoss losses) => losses switch
    {
        FireLoss.Trees => "Wildfire.FireAlert.TreeLoss",
        FireLoss.Harvest => "Wildfire.FireAlert.HarvestLoss",
        FireLoss.Trees | FireLoss.Harvest => "Wildfire.FireAlert.PlantLoss",
        FireLoss.Goods => "Wildfire.FireAlert.GoodsLoss",
        _ => "Wildfire.FireAlert.MixedLoss"
    };

    public void Clear()
    {
        _currentFireStartedCount = 0;
        _currentBuildingStarts = 0;
        _currentFuelSpentCount = 0;
        _currentMaxHeat = 0;
        _spark = null;
        _scoreEvents = default;
        _watchWarning = null;
        _localize = null;
        _fires.Reset(null);
        _currentEvents.Clear();
        _lastNotificationTick = null;
        _lastNotificationPriority = 0;
        Counters = TimberbornPlayerFireAlertCounters.Empty;
    }

    private IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> BuildCurrentEvents(uint tick)
    {
        if (_currentBuildingStarts > 0)
            _currentEvents.Add(new(TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                tick, _currentBuildingStarts, _currentBuildingStarts, _fires.Target, "building on fire"));
        TimberbornWorldConsequenceFeedbackEvent? activeFireEvent =
            CreateActiveFireFeedbackEvent(tick, _currentFireStartedCount - _currentBuildingStarts, _currentFuelSpentCount);
        return activeFireEvent is null
            ? _currentEvents.ToArray()
            : _currentEvents.Append(activeFireEvent.Value).ToArray();
    }

    private TimberbornWorldConsequenceFeedbackEvent? CreateActiveFireFeedbackEvent(
        uint tick,
        int fireStartedCount,
        int fuelSpentCount)
    {
        int alertCount = fireStartedCount + fuelSpentCount;
        return alertCount == 0
            ? null
            : new TimberbornWorldConsequenceFeedbackEvent(
                TimberbornWorldConsequenceFeedbackClass.ActiveFire,
                tick,
                SourceEventCount: alertCount,
                AffectedCellCount: alertCount,
                FocusCellIndex: _fires.Target,
                Detail: fireStartedCount == 0 ? "some fuel has burned away" :
                    _fires.Unreported ? "fire has started" : "fire is active");
    }

    private bool ShouldSuppressByThrottle(uint tick, int urgency)
    {
        if (_lastNotificationTick is not { } last || tick < last) return false;
        int fire = Priority(TimberbornWorldConsequenceFeedbackClass.ActiveFire);
        if (_fires.Recent && (urgency == fire || _currentBuildingStarts > 0 &&
            urgency == Priority(TimberbornWorldConsequenceFeedbackClass.StructureOnFire))) return true;
        if (urgency > _lastNotificationPriority) return false;

        // A fire elsewhere can break through an ordinary spread reminder.
        // Leave critical warnings on screen before reporting a lesser event.
        uint interval = _notificationThrottleTicks;
        if (urgency == Priority(TimberbornWorldConsequenceFeedbackClass.AshAftermath))
            interval = RoutineUpdateInterval;
        else if (urgency < fire)
            interval = FireWarningHistory.ReminderTicks;
        else if (_lastNotificationPriority > fire)
            interval = UrgentUpdateInterval;
        return tick - last < Math.Max(interval, _notificationThrottleTicks);
    }

    private static TimberbornWorldConsequenceFeedbackClass SelectPrimaryClass(
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events)
    {
        return events
            .OrderByDescending(static feedbackEvent => Priority(feedbackEvent.EventClass))
            .ThenByDescending(static feedbackEvent => feedbackEvent.SourceEventCount)
            .Select(static feedbackEvent => feedbackEvent.EventClass)
            .First();
    }

    private static int? SelectFocusCell(IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events)
    {
        return events
            .OrderByDescending(static feedbackEvent => Priority(feedbackEvent.EventClass))
            .Select(static feedbackEvent => feedbackEvent.FocusCellIndex)
            .FirstOrDefault(static cellIndex => cellIndex is not null);
    }

    private string FormatMessage(IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events)
    {
        if (events.Count == 1 && events[0].EventClass == TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath)
            return events[0].Detail;
        // Source counts describe simulation events, not distinct trees, buildings or incidents.
        // Keep those counts in diagnostics; player feedback describes what happened.
        var relevant = events.Where(e => e.EventClass != TimberbornWorldConsequenceFeedbackClass.AshAftermath &&
            (e.EventClass != TimberbornWorldConsequenceFeedbackClass.ActiveFire || _currentFireStartedCount > 0));
        string summary = string.Join("; ", (relevant.Any() ? relevant : events)
            .GroupBy(static feedbackEvent => feedbackEvent.EventClass)
            .Select(static group => group.Aggregate(static (left, right) => left.Combine(right)))
            .OrderByDescending(static feedbackEvent => Priority(feedbackEvent.EventClass))
            .ThenBy(static feedbackEvent => feedbackEvent.EventClass.ToString())
            .Take(2)
            .Select(static feedbackEvent => DescribeConsequence(feedbackEvent)));
        return $"Wildfire: {summary}.";
    }

    private static string DescribeConsequence(TimberbornWorldConsequenceFeedbackEvent feedbackEvent)
    {
        return feedbackEvent.EventClass switch
        {
            TimberbornWorldConsequenceFeedbackClass.ActiveFire or
                TimberbornWorldConsequenceFeedbackClass.StructureOnFire when feedbackEvent.Detail.Length > 0
                => feedbackEvent.Detail,
            TimberbornWorldConsequenceFeedbackClass.ActiveFire => "fire spotted",
            TimberbornWorldConsequenceFeedbackClass.StructureOnFire => "buildings are on fire",
            TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure => "buildings damaged",
            TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss => "plants or resources lost",
            TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath => "beavers in danger",
            TimberbornWorldConsequenceFeedbackClass.AshAftermath => "ash has settled on the ground",
            _ => "fire damage reported",
        };
    }

    private static string FormatClasses(IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events)
    {
        return string.Join(
            ",",
            events
                .Select(static feedbackEvent => feedbackEvent.EventClass.ToString().ToLowerInvariant())
                .Distinct()
                .OrderBy(static value => value));
    }

    private static int Priority(TimberbornWorldConsequenceFeedbackClass eventClass)
    {
        return eventClass switch
        {
            TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath => 50,
            TimberbornWorldConsequenceFeedbackClass.StructureOnFire => 45,
            TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure => 40,
            TimberbornWorldConsequenceFeedbackClass.ActiveFire => 30,
            TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss => 20,
            TimberbornWorldConsequenceFeedbackClass.AshAftermath => 10,
            _ => 0,
        };
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace('\\', '/').Replace('"', '\'');
    }

    private static string FormatNullableNumber(int? value)
    {
        return value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none";
    }
}

public readonly record struct TimberbornPlayerFireNotification(string Message, int? FocusCellIndex);

public interface ITimberbornPlayerNotificationSink
{
    void SendWarning(TimberbornPlayerFireNotification notification);
}

public enum TimberbornWorldConsequenceFeedbackClass
{
    None = 0,
    ActiveFire = 1,
    StructureOnFire = 2,
    BuildingDamageClosure = 3,
    PlantCropResourceLoss = 4,
    BeaverDangerDeath = 5,
    AshAftermath = 6,
}

public sealed record TimberbornWorldConsequenceFeedbackInput(
    uint Tick,
    IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> Events)
{
    internal IReadOnlyList<int>? BuildingIgnitions { get; init; }

    public static readonly TimberbornWorldConsequenceFeedbackInput Empty = new(
        Tick: 0,
        Array.Empty<TimberbornWorldConsequenceFeedbackEvent>());
}

[Flags]
internal enum FireLoss { None = 0, Trees = 1, Harvest = 2, Goods = 4 }

public readonly record struct TimberbornWorldConsequenceFeedbackEvent(
    TimberbornWorldConsequenceFeedbackClass EventClass,
    uint Tick,
    int SourceEventCount,
    int AffectedCellCount,
    int? FocusCellIndex,
    string Detail)
{
    internal FireLoss Loss { get; init; } = FireLoss.None;

    public TimberbornWorldConsequenceFeedbackEvent Combine(TimberbornWorldConsequenceFeedbackEvent other)
    {
        return new TimberbornWorldConsequenceFeedbackEvent(
            EventClass,
            Math.Max(Tick, other.Tick),
            SourceEventCount + other.SourceEventCount,
            AffectedCellCount + other.AffectedCellCount,
            FocusCellIndex ?? other.FocusCellIndex,
            Detail.Length > 0 ? Detail : other.Detail) { Loss = Loss | other.Loss };
    }
}

public interface ITimberbornWorldConsequenceFeedbackSink : ITimberbornFireAlertDispatchSink
{
    void PublishConsequences(TimberbornWorldConsequenceFeedbackInput input);
}
