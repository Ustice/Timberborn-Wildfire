namespace Wildfire.Timberborn.Alerts;

public sealed record TimberbornPlayerFireAlertCounters(
    uint LastAlertTick,
    int LastFireStartedCount,
    int LastFuelSpentCount,
    int LastMaxHeat,
    int? LastFocusCellIndex,
    int TotalSourceEventCount,
    int TotalCoalescedEventCount,
    int ActiveFireEventCount,
    int StructureOnFireEventCount,
    int StructureOnFireCoalescedEventCount,
    int BuildingDamageClosureEventCount,
    int PlantCropResourceLossEventCount,
    int BeaverDangerDeathEventCount,
    int AshAftermathEventCount,
    int TotalNotificationCount,
    int ActiveFireNotificationCount,
    int StructureOnFireNotificationCount,
    int StructureOnFireNotificationSuppressedThrottleCount,
    int StructureOnFirePresentationFailureCount,
    int BuildingDamageClosureNotificationCount,
    int PlantCropResourceLossNotificationCount,
    int BeaverDangerDeathNotificationCount,
    int AshAftermathNotificationCount,
    int NotificationSuppressedThrottleCount,
    int PresentationFailureCount,
    int LogOnlyFallbackCount,
    bool LastNotificationSent,
    bool LastNotificationSuppressed,
    TimberbornWorldConsequenceFeedbackClass LastPrimaryClass,
    string LastMessage)
{
    public static readonly TimberbornPlayerFireAlertCounters Empty = new(
        LastAlertTick: 0,
        LastFireStartedCount: 0,
        LastFuelSpentCount: 0,
        LastMaxHeat: 0,
        LastFocusCellIndex: null,
        TotalSourceEventCount: 0,
        TotalCoalescedEventCount: 0,
        ActiveFireEventCount: 0,
        StructureOnFireEventCount: 0,
        StructureOnFireCoalescedEventCount: 0,
        BuildingDamageClosureEventCount: 0,
        PlantCropResourceLossEventCount: 0,
        BeaverDangerDeathEventCount: 0,
        AshAftermathEventCount: 0,
        TotalNotificationCount: 0,
        ActiveFireNotificationCount: 0,
        StructureOnFireNotificationCount: 0,
        StructureOnFireNotificationSuppressedThrottleCount: 0,
        StructureOnFirePresentationFailureCount: 0,
        BuildingDamageClosureNotificationCount: 0,
        PlantCropResourceLossNotificationCount: 0,
        BeaverDangerDeathNotificationCount: 0,
        AshAftermathNotificationCount: 0,
        NotificationSuppressedThrottleCount: 0,
        PresentationFailureCount: 0,
        LogOnlyFallbackCount: 0,
        LastNotificationSent: false,
        LastNotificationSuppressed: false,
        LastPrimaryClass: TimberbornWorldConsequenceFeedbackClass.None,
        LastMessage: string.Empty);

    public TimberbornPlayerFireAlertCounters AddDispatch(
        uint LastAlertTick,
        int LastFireStartedCount,
        int LastFuelSpentCount,
        int LastMaxHeat,
        int? LastFocusCellIndex,
        int PresentationFailureCount,
        int LogOnlyFallbackCount,
        bool LastNotificationSent,
        bool LastNotificationSuppressed,
        bool LastPresentationFailed,
        TimberbornWorldConsequenceFeedbackClass LastPrimaryClass,
        string LastMessage,
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> Events)
    {
        int sourceEventCount = Events.Sum(static feedbackEvent => feedbackEvent.SourceEventCount);
        int coalescedEventCount = Math.Max(0, sourceEventCount - 1);
        bool sent = LastNotificationSent;
        return this with
        {
            LastAlertTick = LastAlertTick,
            LastFireStartedCount = LastFireStartedCount,
            LastFuelSpentCount = LastFuelSpentCount,
            LastMaxHeat = LastMaxHeat,
            LastFocusCellIndex = LastFocusCellIndex,
            TotalSourceEventCount = TotalSourceEventCount + sourceEventCount,
            TotalCoalescedEventCount = TotalCoalescedEventCount + coalescedEventCount,
            ActiveFireEventCount = ActiveFireEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.ActiveFire),
            StructureOnFireEventCount = StructureOnFireEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.StructureOnFire),
            StructureOnFireCoalescedEventCount = StructureOnFireCoalescedEventCount +
                SumAffectedClass(Events, TimberbornWorldConsequenceFeedbackClass.StructureOnFire),
            BuildingDamageClosureEventCount = BuildingDamageClosureEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure),
            PlantCropResourceLossEventCount = PlantCropResourceLossEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss),
            BeaverDangerDeathEventCount = BeaverDangerDeathEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath),
            AshAftermathEventCount = AshAftermathEventCount +
                SumClass(Events, TimberbornWorldConsequenceFeedbackClass.AshAftermath),
            TotalNotificationCount = TotalNotificationCount + (sent ? 1 : 0),
            ActiveFireNotificationCount = ActiveFireNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.ActiveFire, sent),
            StructureOnFireNotificationCount = StructureOnFireNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.StructureOnFire, sent),
            StructureOnFireNotificationSuppressedThrottleCount =
                StructureOnFireNotificationSuppressedThrottleCount +
                NotificationClassCount(
                    Events,
                    TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                    LastNotificationSuppressed),
            StructureOnFirePresentationFailureCount = StructureOnFirePresentationFailureCount +
                NotificationClassCount(
                    Events,
                    TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                    LastPresentationFailed),
            BuildingDamageClosureNotificationCount = BuildingDamageClosureNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure, sent),
            PlantCropResourceLossNotificationCount = PlantCropResourceLossNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss, sent),
            BeaverDangerDeathNotificationCount = BeaverDangerDeathNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.BeaverDangerDeath, sent),
            AshAftermathNotificationCount = AshAftermathNotificationCount +
                NotificationClassCount(Events, TimberbornWorldConsequenceFeedbackClass.AshAftermath, sent),
            NotificationSuppressedThrottleCount = NotificationSuppressedThrottleCount +
                (LastNotificationSuppressed ? 1 : 0),
            PresentationFailureCount = PresentationFailureCount,
            LogOnlyFallbackCount = LogOnlyFallbackCount,
            LastNotificationSent = LastNotificationSent,
            LastNotificationSuppressed = LastNotificationSuppressed,
            LastPrimaryClass = LastPrimaryClass,
            LastMessage = LastMessage,
        };
    }

    private static int SumClass(
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events,
        TimberbornWorldConsequenceFeedbackClass eventClass)
    {
        return events
            .Where(feedbackEvent => feedbackEvent.EventClass == eventClass)
            .Sum(static feedbackEvent => feedbackEvent.SourceEventCount);
    }

    private static int SumAffectedClass(
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events,
        TimberbornWorldConsequenceFeedbackClass eventClass)
    {
        return events
            .Where(feedbackEvent => feedbackEvent.EventClass == eventClass)
            .Sum(static feedbackEvent => feedbackEvent.AffectedCellCount);
    }

    private static int NotificationClassCount(
        IReadOnlyList<TimberbornWorldConsequenceFeedbackEvent> events,
        TimberbornWorldConsequenceFeedbackClass eventClass,
        bool sent)
    {
        return sent && events.Any(feedbackEvent => feedbackEvent.EventClass == eventClass) ? 1 : 0;
    }
}
