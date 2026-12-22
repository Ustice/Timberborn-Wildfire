namespace Wildfire.Core.Tests;

public sealed partial class TimberbornBeaverFieldBehaviorTests
{
    [Fact]
    public void MissingObservationsCannotRecoverAWorkerAndAnySmokeSampleKeepsThePenalty()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        var smoke = Classification("a", respiratory: 1);
        dispatcher.Dispatch(Snapshot([smoke, Classification("b", respiratory: 1)]), 10);
        dispatcher.Dispatch(Snapshot([Classification("a"), smoke]), 11);
        dispatcher.Dispatch(Snapshot([smoke, Classification("a")]), 12);
        Assert.Empty(actuator.RecoveredEntries);

        dispatcher.Dispatch(Snapshot([Classification("b"), Classification("b")]), 13);
        Assert.Equal("b", Assert.Single(actuator.RecoveredEntries).BeaverId);
        dispatcher.Dispatch(Snapshot([Classification("a")]), 14);
        Assert.Equal(["b", "a"], actuator.RecoveredEntries.Select(entry => entry.BeaverId));
    }

    [Fact]
    public void NewResidentsGoFirstEvenWhenPreviousDecisionsWereAtTickZero()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink(),
            new(DecisionCooldownTicks: 1, MaxDecisionsPerDispatch: 2));
        var known = Classification("a", respiratory: 1);
        var first = Classification("z", respiratory: 1);
        dispatcher.Dispatch(Snapshot([known]), 0);
        dispatcher.Dispatch(Snapshot([known, first, Classification("z", toxic: 1)]), 1);

        Assert.Equal(["a", "z", "a"], actuator.Decisions.Select(d => d.BeaverId));
        Assert.Equal(TimberbornBeaverFieldBehaviorVariant.Smoke, actuator.Decisions[1].Variant);
        Assert.Equal(1, dispatcher.Counters.DecisionsSkippedCooldown);
    }

    [Fact]
    public void ACallbackCannotReplaceTheRemainingObservationsInTheOuterBatch()
    {
        var actuator = new RecordingActuator(TimberbornBeaverFieldBehaviorActuatorStatus.Applied);
        var dispatcher = new TimberbornBeaverFieldBehaviorDispatcher(actuator, new RecordingFireLogSink());
        dispatcher.Dispatch(Snapshot([]), 1);
        actuator.OnApply = () =>
        {
            actuator.OnApply = null;
            dispatcher.Dispatch(Snapshot([Classification("c", steam: 1)]), 2);
        };
        dispatcher.Dispatch(Snapshot([Classification("b", steam: 1), Classification("a", steam: 1)]), 2);
        Assert.Equal(["a", "c", "b"], actuator.Decisions.Select(d => d.BeaverId));
    }

    [Fact]
    public void PublicSnapshotsOwnTheirSamplesAndIncludeEveryExposureCategory()
    {
        var rows = new[] { Classification("a", 1, 2, 3, 4, 5, 6), Classification("b", steam: 2), Classification("c") };
        var report = Snapshot(rows);
        rows[0] = Classification("changed");
        Assert.Equal("a", report.Classifications[0].BeaverId);
        Assert.Equal(2, report.ExposedBeavers);
        Assert.Equal((1, 2, 3, 4, 7, 6), (report.RespiratoryExposureCells, report.BurnExposureCells,
            report.ContaminatedSmokeCells, report.ToxicExposureCells, report.SteamCells, report.TaintedAftermathCells));
    }
}
